// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.Extensions.Logging;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Encoder.Analysis;
using NoMercy.Events;
using NoMercy.Events.Library;
using NoMercy.Events.Media;
using NoMercy.MediaProcessing.Common;
using NoMercy.MediaProcessing.Files;
using NoMercy.MediaProcessing.Files.Parsing;
using NoMercy.MediaProcessing.Jobs;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.MediaProcessing.Music;
using NoMercy.NmSystem;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Dto;
using NoMercy.NmSystem.Extensions;
using NoMercy.NmSystem.Lifecycle;
using NoMercy.PluginSdk.Hooks;
using NoMercy.Providers.TMDB.Client;
using NoMercy.Providers.TMDB.Models.Movies;
using NoMercy.Providers.TMDB.Models.Shared;
using NoMercy.Providers.TMDB.Models.TV;
using NoMercy.Storage;
using NoMercyQueue.Core.Interfaces;

namespace NoMercy.MediaProcessing.Libraries;

public class LibraryManager(
    LibraryRepository libraryRepository,
    JobDispatcher jobDispatcher,
    MediaContext mediaContext,
    IStorageDriver storageDriver,
    IStorageFactory storageFactory,
    IMediaAnalyzer mediaAnalyzer,
    IFilenameParserPipeline filenameParser,
    ILogger<LibraryManager> logger,
    IEventBus? eventBus = null,
    IPluginMediaSourceProvider? pluginMediaSources = null,
    IRecordingIdentifier? recordingIdentifier = null
) : BaseManager, ILibraryManager
{
    private Library? _library;
    private int _importsQueued;

    // Only jobs the queue accepted count: a payload it already holds is dropped,
    // and a listener waiting for that job's finish would wait for nothing.
    private async Task PublishImportsQueued(IEventBus? bus)
    {
        if (bus is null || _library is null)
            return;

        await bus.PublishAsync(
            new LibraryImportsQueuedEvent
            {
                LibraryId = _library.Id,
                LibraryName = _library.Title,
                Count = Volatile.Read(ref _importsQueued),
            }
        );
    }

    private void DispatchImport(IShouldQueue job)
    {
        if (jobDispatcher.DispatchTracked(job) is not null)
            Interlocked.Increment(ref _importsQueued);
    }

    public async Task ProcessLibrary(Ulid id, Ulid? folderId = null)
    {
        _library = await libraryRepository.GetLibraryWithFolders(id);
        if (_library is null)
            return;

        List<Folder>? scanTargets = SelectScanTargets(_library, folderId);
        if (scanTargets is null)
            return;

        Stopwatch stopwatch = Stopwatch.StartNew();
        int itemsFound = 0;
        _importsQueued = 0;

        IEventBus? bus =
            eventBus ?? (EventBusProvider.IsConfigured ? EventBusProvider.Current : null);

        if (bus is not null)
        {
            await bus.PublishAsync(
                new LibraryScanStartedEvent
                {
                    LibraryId = _library.Id,
                    LibraryName = _library.Title,
                }
            );
        }

        // Pass the whole Folder (DriverId + Path) so the scan can hit the
        // right backend (NFS / S3 / WebDAV / local). Flattening to a bare
        // string path was making every scan run against the local injected
        // driver — remote folders returned 0 results silently.
        List<Folder> targets = scanTargets;

        int depth = GetDepth();
        ConcurrentBag<ScannedMusicFolder> scannedMusicFolders = [];

        await Parallel.ForEachAsync(
            targets,
            SystemParallelism.Options,
            async (folder, ct) =>
            {
                await BackgroundWork.WaitWhilePausedAsync(ct);
                logger.LogInformation("Scanning {Path}", folder.Path);
                switch (_library.Type)
                {
                    case MediaTypes.MusicMediaType:
                        int audioCount = await ScanAudioFolder(folder, depth);
                        Interlocked.Add(ref itemsFound, audioCount);
                        if (audioCount > 0)
                            scannedMusicFolders.Add(new(folder));
                        break;
                    case MediaTypes.AnimeMediaType:
                    case MediaTypes.TvMediaType:
                    case MediaTypes.MovieMediaType:
                        int videoCount = await ScanVideoFolder(folder, depth);
                        Interlocked.Add(ref itemsFound, videoCount);
                        break;
                }
            }
        );

        await PruneMissingTracks(scannedMusicFolders);
        await PublishImportsQueued(bus);
        stopwatch.Stop();

        if (bus is not null)
        {
            await bus.PublishAsync(
                new LibraryScanCompletedEvent
                {
                    LibraryId = _library.Id,
                    LibraryName = _library.Title,
                    ItemsFound = itemsFound,
                    Duration = stopwatch.Elapsed,
                }
            );
        }

        logger.LogInformation("Scanning done");
    }

    // A null folderId means every folder; an id outside the library scans nothing, never everything.
    private List<Folder>? SelectScanTargets(Library library, Ulid? folderId)
    {
        List<Folder> folders =
        [
            .. library.FolderLibraries.Select(folderLibrary => folderLibrary.Folder),
        ];
        if (folderId is null)
            return folders;

        List<Folder> matching = [.. folders.Where(folder => folder.Id == folderId)];
        if (matching.Count > 0)
            return matching;

        logger.LogWarning(
            "Folder {FolderId} is not part of library {LibraryId}; nothing scanned",
            folderId,
            library.Id
        );
        return null;
    }

    // OnlyUnder null = the whole folder was listed.
    private sealed record ScannedMusicFolder(
        Folder Folder,
        IReadOnlyCollection<string>? OnlyUnder = null
    );

    // Only folders the scan just listed are reconciled: an empty listing means an unreadable
    // share, and then every file would look gone.
    private async Task PruneMissingTracks(IEnumerable<ScannedMusicFolder> scannedFolders)
    {
        MusicTrackReconciler reconciler = new(mediaContext, logger, recordingIdentifier);
        foreach ((Folder folder, IReadOnlyCollection<string>? onlyUnder) in scannedFolders)
        {
            await BackgroundWork.WaitWhilePausedAsync();
            try
            {
                IStorage folderStorage = storageFactory.For(
                    folder.Id,
                    folder.DriverId,
                    string.Empty
                );
                await reconciler.ReconcileAsync(
                    folder.Id,
                    ResolveScanRoot(folderStorage, folder.Path),
                    folderStorage.Driver,
                    onlyUnder,
                    force: true
                );
            }
            catch (Exception e)
            {
                logger.LogError(e, "Pruning missing tracks of {Path} failed", folder.Path);
            }
        }
    }

    public async Task<bool> ProcessNewLibraryItems(
        Ulid id,
        Ulid? folderId = null,
        DateTime? changedSince = null
    )
    {
        _library = await libraryRepository.GetLibraryWithFolders(id);
        if (_library is null)
            return false;

        List<Folder>? scanTargets = SelectScanTargets(_library, folderId);
        if (scanTargets is null)
            return false;

        Stopwatch stopwatch = Stopwatch.StartNew();
        int itemsFound = 0;
        _importsQueued = 0;

        IEventBus? bus =
            eventBus ?? (EventBusProvider.IsConfigured ? EventBusProvider.Current : null);

        if (bus is not null)
        {
            await bus.PublishAsync(
                new LibraryScanStartedEvent
                {
                    LibraryId = _library.Id,
                    LibraryName = _library.Title,
                }
            );
        }

        HashSet<string> existingFolders = await libraryRepository.GetExistingFolderNamesAsync(
            id,
            _library.Type
        );

        // See comment in ProcessLibrary — pass the Folder so the scan
        // resolves the right driver per folder.
        List<Folder> targets = scanTargets;

        int depth = GetDepth();
        ConcurrentBag<ScannedMusicFolder> scannedMusicFolders = [];
        bool isEveryFolderListed = targets.Count > 0;

        await Parallel.ForEachAsync(
            targets,
            SystemParallelism.Options,
            async (folder, ct) =>
            {
                await BackgroundWork.WaitWhilePausedAsync(ct);
                logger.LogInformation("Scanning for new items in {Path}", folder.Path);
                (int Found, bool IsListed) scanned = _library.Type switch
                {
                    MediaTypes.MusicMediaType => await ScanNewAudioFolder(
                        folder,
                        depth,
                        existingFolders,
                        scannedMusicFolders,
                        changedSince
                    ),
                    MediaTypes.AnimeMediaType
                    or MediaTypes.TvMediaType
                    or MediaTypes.MovieMediaType => await ScanNewVideoFolder(
                        folder,
                        depth,
                        existingFolders,
                        changedSince
                    ),
                    _ => (0, false),
                };
                Interlocked.Add(ref itemsFound, scanned.Found);
                if (!scanned.IsListed)
                    isEveryFolderListed = false;
            }
        );

        await PruneMissingTracks(scannedMusicFolders);
        await PublishImportsQueued(bus);
        stopwatch.Stop();

        if (bus is not null)
        {
            await bus.PublishAsync(
                new LibraryScanCompletedEvent
                {
                    LibraryId = _library.Id,
                    LibraryName = _library.Title,
                    ItemsFound = itemsFound,
                    Duration = stopwatch.Elapsed,
                }
            );
        }

        logger.LogInformation("Scan for new items done — {ItemsFound} new items found", itemsFound);
        return isEveryFolderListed;
    }

    // The IStorage facade's GetFullPath joins the configured backend root:
    // LocalStorage resolves the relative folder path against its rootPath guard,
    // producing the real absolute scan path. Remote backends (NFS/S3/WebDAV) do
    // not implement the facade escape-hatch and throw NotSupportedException; for
    // those the low-level driver already embeds its export/prefix, so resolve
    // through it. Using the driver for LOCAL would canonicalize against the
    // process CWD (the local driver is a shared, root-less singleton) and scan a
    // path that does not exist — the "0 subfolders" discovery bug.
    internal static string ResolveScanRoot(IStorage storage, string folderPath) =>
        storage.ResolveBackendPath(folderPath);

    // A music folder is new when it is not an imported album and holds an album folder the
    // library lacks. Paths are compared by their last segments, so the root does not matter.
    // An unknown folder with no audio is a leftover (Album.Folder follows a relocated album).
    internal static bool HoldsNewAlbum(
        MediaFolderExtend folder,
        int depth,
        HashSet<string> existingAlbumPaths,
        Func<MediaFolderExtend, bool> holdsAudio
    )
    {
        if (existingAlbumPaths.Contains(TailKey(folder.Path, depth)))
            return false;

        List<MediaFolderExtend> children = [.. folder.SubFolders ?? []];
        return children.Count == 0
            ? holdsAudio(folder)
            : children.Any(child =>
                !existingAlbumPaths.Contains(TailKey(child.Path, depth + 1)) && holdsAudio(child)
            );
    }

    private bool HoldsAudio(IStorageDriver driver, MediaFolderExtend folder)
    {
        try
        {
            return driver
                .EnumerateFileSystemEntries(folder.Path, "*", SearchOption.AllDirectories)
                .Any(entry => MediaScan.IsTitleAudioExtension(Path.GetExtension(entry)));
        }
        catch (Exception e)
        {
            logger.LogWarning(
                "Could not read {Path}, counting it as new: {Message}",
                folder.Path,
                e.Message
            );
            return true;
        }
    }

    internal static string TailKey(string path, int segments) =>
        LibraryRepository.NormalizeAlbumPath(
            string.Join(
                '/',
                path.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries).TakeLast(segments)
            )
        );

    private async Task<(int Found, bool IsListed)> ScanNewVideoFolder(
        Folder folder,
        int depth,
        HashSet<string> existingFolders,
        DateTime? changedSince
    )
    {
        // Mount at configured root; MediaScan walks via absolute paths.
        IStorage folderStorage = storageFactory.For(folder.Id, folder.DriverId, string.Empty);
        await using MediaScan mediaScan = new(folderStorage.Driver);
        // Resolve the scan root through the facade so a LOCAL folder joins its
        // configured driver rootPath. The local driver is a shared, root-less
        // singleton (the root lives in the facade's guard), so driver.GetFullPath
        // canonicalizes a relative folder path against the process CWD -> a path
        // that does not exist -> "0 subfolders". ResolveScanRoot falls back to the
        // driver only for remote backends, whose driver embeds its own export.
        string scanRoot = ResolveScanRoot(folderStorage, folder.Path);
        if (changedSince is { } since)
            mediaScan.OnlyFolders(
                NewItemFolders.NewTitles(
                    existingFolders,
                    () => folderStorage.Driver.GetLastWriteTimeUtc(scanRoot),
                    since
                )
            );
        ConcurrentBag<MediaFolderExtend> rootFolders = await mediaScan.Process(scanRoot, depth);

        List<MediaFolderExtend> newFolders =
        [
            .. rootFolders.Where(f => !existingFolders.Contains(f.Name.NormalizeForComparison())),
        ];

        IEventBus? bus =
            eventBus ?? (EventBusProvider.IsConfigured ? EventBusProvider.Current : null);

        if (bus is not null && _library is not null)
        {
            foreach (MediaFolderExtend mediaFolder in newFolders)
            {
                await bus.PublishAsync(
                    new MediaDiscoveredEvent
                    {
                        FilePath = mediaFolder.Path,
                        LibraryId = _library.Id,
                        DetectedType = _library.Type,
                    }
                );
            }
        }

        await Parallel.ForEachAsync(
            newFolders.OrderBy(f => f.Path),
            SystemParallelism.Options,
            async (rootFolder, ct) =>
            {
                await BackgroundWork.WaitWhilePausedAsync(ct);
                await ProcessVideoFolder(rootFolder);
            }
        );

        logger.LogInformation(
            "Found {Count} new subfolders (skipped {Count2} existing)",
            [newFolders.Count, rootFolders.Count - newFolders.Count]
        );
        return (newFolders.Count, mediaScan.RootHadEntries);
    }

    private async Task<(int Found, bool IsListed)> ScanNewAudioFolder(
        Folder folder,
        int depth,
        HashSet<string> existingFolders,
        ConcurrentBag<ScannedMusicFolder> scannedFolders,
        DateTime? changedSince
    )
    {
        // Mount at configured root; MediaScan walks via absolute paths.
        IStorage folderStorage = storageFactory.For(folder.Id, folder.DriverId, string.Empty);
        await using MediaScan mediaScan = new(folderStorage.Driver);
        // Resolve the scan root through the facade so a LOCAL folder joins its
        // configured driver rootPath. The local driver is a shared, root-less
        // singleton (the root lives in the facade's guard), so driver.GetFullPath
        // canonicalizes a relative folder path against the process CWD -> a path
        // that does not exist -> "0 subfolders". ResolveScanRoot falls back to the
        // driver only for remote backends, whose driver embeds its own export.
        string scanRoot = ResolveScanRoot(folderStorage, folder.Path);
        if (changedSince is { } since)
            mediaScan.OnlyFolders(
                NewItemFolders.ChangedArtists(
                    existingFolders,
                    depth,
                    () => folderStorage.Driver.GetLastWriteTimeUtc(scanRoot),
                    since
                )
            );
        List<MediaFolderExtend> rootFolders =
        [
            // One level deeper than the folders that get dispatched: their children are
            // the album folders the library is checked against.
            .. (await mediaScan.DisableRegexFilter().Process(scanRoot, depth + 1)).SelectMany(r =>
                r.SubFolders ?? []
            ),
        ];

        if (rootFolders.Count > 0)
            scannedFolders.Add(
                new(folder, changedSince is null ? null : [.. rootFolders.Select(f => f.Path)])
            );

        List<MediaFolderExtend> newFolders =
        [
            .. rootFolders.Where(f =>
                HoldsNewAlbum(f, depth, existingFolders, d => HoldsAudio(folderStorage.Driver, d))
            ),
        ];

        IEventBus? bus =
            eventBus ?? (EventBusProvider.IsConfigured ? EventBusProvider.Current : null);

        if (bus is not null && _library is not null)
        {
            foreach (MediaFolderExtend mediaFolder in newFolders)
            {
                await bus.PublishAsync(
                    new MediaDiscoveredEvent
                    {
                        FilePath = mediaFolder.Path,
                        LibraryId = _library.Id,
                        DetectedType = _library.Type,
                    }
                );
            }
        }

        await Parallel.ForEachAsync(
            newFolders.OrderBy(f => f.Path),
            SystemParallelism.Options,
            async (rootFolder, ct) =>
            {
                await BackgroundWork.WaitWhilePausedAsync(ct);
                ProcessMusicFolder(rootFolder);
            }
        );

        logger.LogInformation(
            "Found {Count} new subfolders (skipped {Count2} existing)",
            [newFolders.Count, rootFolders.Count - newFolders.Count]
        );
        return (newFolders.Count, mediaScan.RootHadEntries);
    }

    private async Task<int> ScanVideoFolder(Folder folder, int depth)
    {
        // Mount at configured root; MediaScan walks via absolute paths.
        IStorage folderStorage = storageFactory.For(folder.Id, folder.DriverId, string.Empty);
        await using MediaScan mediaScan = new(folderStorage.Driver);
        // Resolve the scan root through the facade so a LOCAL folder joins its
        // configured driver rootPath. The local driver is a shared, root-less
        // singleton (the root lives in the facade's guard), so driver.GetFullPath
        // canonicalizes a relative folder path against the process CWD -> a path
        // that does not exist -> "0 subfolders". ResolveScanRoot falls back to the
        // driver only for remote backends, whose driver embeds its own export.
        string scanRoot = ResolveScanRoot(folderStorage, folder.Path);
        ConcurrentBag<MediaFolderExtend> rootFolders = await mediaScan.Process(scanRoot, depth);

        IEventBus? bus =
            eventBus ?? (EventBusProvider.IsConfigured ? EventBusProvider.Current : null);

        if (bus is not null && _library is not null)
        {
            foreach (MediaFolderExtend mediaFolder in rootFolders)
            {
                await bus.PublishAsync(
                    new MediaDiscoveredEvent
                    {
                        FilePath = mediaFolder.Path,
                        LibraryId = _library.Id,
                        DetectedType = _library.Type,
                    }
                );
            }
        }

        await Parallel.ForEachAsync(
            rootFolders.OrderBy(f => f.Path),
            SystemParallelism.Options,
            async (rootFolder, ct) =>
            {
                await BackgroundWork.WaitWhilePausedAsync(ct);
                await ProcessVideoFolder(rootFolder);
            }
        );

        logger.LogInformation("Found {Count} subfolders", rootFolders.Count);
        return rootFolders.Count;
    }

    private async Task<int> ScanAudioFolder(Folder folder, int depth)
    {
        // Mount at configured root; MediaScan walks via absolute paths.
        IStorage folderStorage = storageFactory.For(folder.Id, folder.DriverId, string.Empty);
        await using MediaScan mediaScan = new(folderStorage.Driver);
        // Resolve the scan root through the facade so a LOCAL folder joins its
        // configured driver rootPath. The local driver is a shared, root-less
        // singleton (the root lives in the facade's guard), so driver.GetFullPath
        // canonicalizes a relative folder path against the process CWD -> a path
        // that does not exist -> "0 subfolders". ResolveScanRoot falls back to the
        // driver only for remote backends, whose driver embeds its own export.
        string scanRoot = ResolveScanRoot(folderStorage, folder.Path);
        List<MediaFolderExtend> rootFolders =
        [
            .. (await mediaScan.DisableRegexFilter().Process(scanRoot, depth)).SelectMany(r =>
                r.SubFolders ?? []
            ),
        ];

        IEventBus? bus =
            eventBus ?? (EventBusProvider.IsConfigured ? EventBusProvider.Current : null);

        if (bus is not null && _library is not null)
        {
            foreach (MediaFolderExtend mediaFolder in rootFolders)
            {
                await bus.PublishAsync(
                    new MediaDiscoveredEvent
                    {
                        FilePath = mediaFolder.Path,
                        LibraryId = _library.Id,
                        DetectedType = _library.Type,
                    }
                );
            }
        }

        await Parallel.ForEachAsync(
            rootFolders.OrderBy(f => f.Path),
            SystemParallelism.Options,
            async (rootFolder, ct) =>
            {
                await BackgroundWork.WaitWhilePausedAsync(ct);
                ProcessMusicFolder(rootFolder);
            }
        );

        logger.LogInformation("Found {Count} subfolders", rootFolders.Count);
        return rootFolders.Count;
    }

    private async Task ProcessVideoFolder(MediaFolderExtend path)
    {
        if (_library is null)
            return;
        switch (_library.Type)
        {
            case MediaTypes.MovieMediaType:
            {
                await ProcessMovieFolder(path);
                break;
            }
            case MediaTypes.AnimeMediaType:
            case MediaTypes.TvMediaType:
            {
                await ProcessTvFolder(path);
                break;
            }
        }
    }

    private async Task ProcessMovieFolder(MediaFolderExtend folderExtend)
    {
        if (_library is null)
            return;

        logger.LogInformation("Processing movie folder {Path}", folderExtend.Path);

        using TmdbSearchClient tmdbSearchClient = new();
        TmdbPaginatedResponse<TmdbMovie>? paginatedMovieResponse = await tmdbSearchClient.Movie(
            folderExtend.Parsed.Title!,
            folderExtend.Parsed.Year
        );

        if (paginatedMovieResponse?.Results.Count <= 0)
            return;

        TmdbMovie? movie = TitleMatchScorer.PickBest(
            paginatedMovieResponse?.Results ?? [],
            result => result.Title,
            result => result.OriginalTitle,
            result => result.ReleaseDate,
            folderExtend.Parsed.Title!,
            folderExtend.Parsed.Year
        );
        if (movie is null)
            return;

        DispatchImport(new MovieImportJob { Id = movie.Id, LibraryId = _library.Id });
    }

    private async Task ProcessTvFolder(MediaFolderExtend folderExtend)
    {
        if (_library is null)
            return;

        logger.LogInformation("Processing tv folder {Path}", folderExtend.Path);

        using TmdbSearchClient tmdbSearchClient = new();
        TmdbPaginatedResponse<TmdbTvShow>? paginatedTvShowResponse = await tmdbSearchClient.TvShow(
            folderExtend.Parsed.Title!,
            folderExtend.Parsed.Year
        );

        if (paginatedTvShowResponse?.Results.Count <= 0)
            return;

        TmdbTvShow? show = TitleMatchScorer.PickBest(
            paginatedTvShowResponse?.Results ?? [],
            result => result.Name,
            result => result.OriginalName,
            result => result.FirstAirDate,
            folderExtend.Parsed.Title!,
            folderExtend.Parsed.Year
        );
        if (show is null)
            return;

        DispatchImport(new ShowImportJob { Id = show.Id, LibraryId = _library.Id });
    }

    private void ProcessMusicFolder(MediaFolderExtend baseFolderExtend)
    {
        if (_library is null)
            return;

        DispatchImport(
            new ReleaseImportJob { InputFolder = baseFolderExtend.Path, LibraryId = _library.Id }
        );
    }

    private int GetDepth()
    {
        if (_library is null)
            return 0;

        return _library.Type switch
        {
            MediaTypes.MovieMediaType or MediaTypes.TvMediaType or MediaTypes.AnimeMediaType => 1,
            MediaTypes.MusicMediaType => 2,
            _ => 1,
        };
    }

    public void Dispose()
    {
        libraryRepository.Dispose();
    }

    public async ValueTask DisposeAsync()
    {
        await libraryRepository.DisposeAsync();
    }

    public async Task<Library?> RescanFiles(Ulid libraryId, int id)
    {
        Library? library = await libraryRepository.GetLibraryByIdWithFolders(libraryId);
        if (library is null)
        {
            logger.LogWarning("Library with ID {LibraryId} not found", libraryId);
            return null;
        }

        FileRepository fileRepository = new(mediaContext, storageDriver);
        FileManager fileManager = new(
            fileRepository,
            storageFactory,
            mediaAnalyzer,
            filenameParser,
            pluginMediaSources ?? NullPluginMediaSourceProvider.Instance
        );

        _ = await fileManager.FindFiles(id, library);

        return library;
    }
}
