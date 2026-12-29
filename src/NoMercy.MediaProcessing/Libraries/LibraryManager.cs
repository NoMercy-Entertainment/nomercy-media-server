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
using NoMercyQueue.Core.Progress;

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

    public async Task ProcessLibrary(Ulid id, Ulid? folderId = null, IJobProgress? progress = null)
    {
        int? itemsFound = await ScanFolders(id, folderId, progress, _ =>
            Task.FromResult<FolderScan>(RescanFolder)
        );

        if (itemsFound is not null)
            logger.LogInformation("Scanning done");
    }

    private Task<int> RescanFolder(Folder folder, int depth, ConcurrentBag<Folder> scanned)
    {
        logger.LogInformation("Scanning {Path}", folder.Path);
        return ScanFolderOfType(
            folder,
            audio: async () =>
            {
                int audioCount = await ScanAudioFolder(folder, depth);
                if (audioCount > 0)
                    scanned.Add(folder);
                return audioCount;
            },
            video: () => ScanVideoFolder(folder, depth)
        );
    }

    private Task<int> ScanNewItems(
        Folder folder,
        int depth,
        HashSet<string> existing,
        ConcurrentBag<Folder> scanned,
        bool newItemsOnly
    )
    {
        logger.LogInformation("Scanning for new items in {Path}", folder.Path);
        return ScanFolderOfType(
            folder,
            audio: () => ScanNewAudioFolder(folder, depth, existing, scanned, newItemsOnly),
            video: () => ScanNewVideoFolder(folder, depth, existing, newItemsOnly)
        );
    }

    private delegate Task<int> FolderScan(
        Folder folder,
        int depth,
        ConcurrentBag<Folder> scannedMusicFolders
    );

    // Runs the scan the library's media type calls for; a type with no scan finds nothing.
    private async Task<int> ScanFolderOfType(
        Folder folder,
        Func<Task<int>> audio,
        Func<Task<int>> video
    )
    {
        switch (_library!.Type)
        {
            case MediaTypes.MusicMediaType:
                return await audio();
            case MediaTypes.AnimeMediaType:
            case MediaTypes.TvMediaType:
            case MediaTypes.MovieMediaType:
                return await video();
            default:
                return 0;
        }
    }

    // The scan shared by a rescan and a new-items scan: the events around it, the folders in
    // parallel, the finished folders reported as a share of all of them. Null: nothing to scan.
    private async Task<int?> ScanFolders(
        Ulid id,
        Ulid? folderId,
        IJobProgress? progress,
        Func<Library, Task<FolderScan>> prepareScan
    )
    {
        _library = await libraryRepository.GetLibraryWithFolders(id);
        if (_library is null)
            return null;

        // The whole Folder (DriverId + Path), so a remote folder scans its own backend.
        List<Folder>? targets = SelectScanTargets(_library, folderId);
        if (targets is null)
            return null;

        Stopwatch stopwatch = Stopwatch.StartNew();
        _importsQueued = 0;
        IEventBus? bus = CurrentBus();
        await PublishScanStarted(bus);

        FolderScan scan = await prepareScan(_library);
        ConcurrentBag<Folder> scannedMusicFolders = [];
        int itemsFound = await ScanTargets(targets, scan, scannedMusicFolders, progress);

        await PruneMissingTracks(scannedMusicFolders);
        await PublishImportsQueued(bus);
        stopwatch.Stop();
        await PublishScanCompleted(bus, itemsFound, stopwatch.Elapsed);

        return itemsFound;
    }

    private IEventBus? CurrentBus() =>
        eventBus
        ?? (
            EventBusProvider.IsConfigured switch
            {
                true => EventBusProvider.Current,
                false => null,
            }
        );

    private async Task<int> ScanTargets(
        List<Folder> targets,
        FolderScan scan,
        ConcurrentBag<Folder> scannedMusicFolders,
        IJobProgress? progress
    )
    {
        int itemsFound = 0;
        int foldersDone = 0;
        int depth = GetDepth();

        await Parallel.ForEachAsync(targets, SystemParallelism.Options, async (folder, ct) =>
        {
            await BackgroundWork.WaitWhilePausedAsync(ct);
            Interlocked.Add(ref itemsFound, await scan(folder, depth, scannedMusicFolders));

            int done = Interlocked.Increment(ref foldersDone);
            progress?.Report(100.0 * done / targets.Count);
        });

        return itemsFound;
    }

    private async Task PublishScanStarted(IEventBus? bus)
    {
        if (bus is not null)
            await bus.PublishAsync(
                new LibraryScanStartedEvent
                {
                    LibraryId = _library!.Id,
                    LibraryName = _library.Title,
                }
            );
    }

    private async Task PublishScanCompleted(IEventBus? bus, int itemsFound, TimeSpan duration)
    {
        if (bus is not null)
            await bus.PublishAsync(
                new LibraryScanCompletedEvent
                {
                    LibraryId = _library!.Id,
                    LibraryName = _library.Title,
                    ItemsFound = itemsFound,
                    Duration = duration,
                }
            );
    }

    // A null folderId means every folder; an id outside the library scans nothing, never everything.
    private List<Folder>? SelectScanTargets(Library library, Ulid? folderId)
    {
        List<Folder> folders =
        [
            .. library.FolderLibraries.Select(folderLibrary => folderLibrary.Folder),
        ];
        if (folderId is null)
            return WithoutGoneFolders(folders);

        List<Folder> matching = [.. folders.Where(folder => folder.Id == folderId)];
        if (matching.Count > 0)
            return WithoutGoneFolders(matching);

        logger.LogWarning(
            "Folder {FolderId} is not part of library {LibraryId}; nothing scanned",
            folderId,
            library.Id
        );
        return null;
    }

    // A folder whose path is gone is skipped, so one missing drive does not fail the scan.
    private List<Folder> WithoutGoneFolders(List<Folder> folders)
    {
        List<Folder> present = [];
        foreach (Folder folder in folders)
        {
            if (
                LibraryFolderAvailability.IsPresent(
                    storageFactory: storageFactory,
                    folderId: folder.Id,
                    driverId: folder.DriverId,
                    path: folder.Path
                )
            )
                present.Add(folder);
            else
                logger.LogWarning("Folder {Path} is gone; skipped by the scan", folder.Path);
        }

        return present;
    }

    // Only folders the scan just listed are reconciled: an empty listing means an unreadable
    // share, and then every file would look gone.
    private async Task PruneMissingTracks(IEnumerable<Folder> scannedFolders)
    {
        MusicTrackReconciler reconciler = new(mediaContext, logger, recordingIdentifier);
        foreach (Folder folder in scannedFolders)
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
                    force: true
                );
            }
            catch (Exception e)
            {
                logger.LogError(e, "Pruning missing tracks of {Path} failed", folder.Path);
            }
        }
    }

    public async Task ProcessNewLibraryItems(
        Ulid id,
        Ulid? folderId = null,
        IJobProgress? progress = null,
        bool newItemsOnly = false
    )
    {
        int? itemsFound = await ScanFolders(id, folderId, progress, async library =>
        {
            HashSet<string> existing = await libraryRepository.GetExistingFolderNamesAsync(
                id,
                library.Type
            );
            return (folder, depth, scanned) =>
                ScanNewItems(folder, depth, existing, scanned, newItemsOnly);
        });

        if (itemsFound is not null)
            logger.LogInformation(
                "Scan for new items done — {ItemsFound} new items found",
                itemsFound
            );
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
        return (children.Count == 0) switch
        {
            true => holdsAudio(folder),
            false => children.Any(child =>
                !existingAlbumPaths.Contains(TailKey(child.Path, depth + 1)) && holdsAudio(child)
            ),
        };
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

    private static string TailKey(string path, int segments) =>
        LibraryRepository.NormalizeAlbumPath(
            string.Join(
                '/',
                path.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries).TakeLast(segments)
            )
        );

    private async Task<int> ScanNewVideoFolder(
        Folder folder,
        int depth,
        HashSet<string> existingFolders,
        bool newItemsOnly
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
        if (newItemsOnly)
            mediaScan.OnlyFolders(NewItemFolders.UnknownTitles(existingFolders));
        ConcurrentBag<MediaFolderExtend> rootFolders = await mediaScan.Process(scanRoot, depth);

        List<MediaFolderExtend> newFolders =
        [
            .. rootFolders.Where(f => !existingFolders.Contains(f.Name.NormalizeForComparison())),
        ];

        IEventBus? bus = eventBus
            ?? (
                EventBusProvider.IsConfigured switch
                {
                    true => EventBusProvider.Current,
                    false => null,
                }
            );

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
        return newFolders.Count;
    }

    private async Task<int> ScanNewAudioFolder(
        Folder folder,
        int depth,
        HashSet<string> existingFolders,
        ConcurrentBag<Folder> scannedFolders,
        bool newItemsOnly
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
        // Every artist is listed. Taking the folders from the parent listing saves a round trip
        // and three time reads for each one; album folders are only names in that listing.
        if (newItemsOnly)
            mediaScan.OnlyFolders(_ => true);
        List<MediaFolderExtend> rootFolders =
        [
            // One level deeper than the folders that get dispatched: their children are
            // the album folders the library is checked against.
            .. (await mediaScan.DisableRegexFilter().Process(scanRoot, depth + 1)).SelectMany(r =>
                r.SubFolders ?? []
            ),
        ];

        // A new-names scan reads no album folder, so it cannot tell which tracks are gone.
        if (!newItemsOnly && rootFolders.Count > 0)
            scannedFolders.Add(folder);

        // Each unknown album folder costs a listing; one after the other that is minutes on a NAS.
        ConcurrentBag<MediaFolderExtend> newFolders = [];
        await Parallel.ForEachAsync(
            rootFolders,
            SystemParallelism.Options,
            async (rootFolder, ct) =>
            {
                await BackgroundWork.WaitWhilePausedAsync(ct);
                if (
                    HoldsNewAlbum(rootFolder, depth, existingFolders, album =>
                        HoldsAudio(folderStorage.Driver, album)
                    )
                )
                    newFolders.Add(rootFolder);
            }
        );

        IEventBus? bus = eventBus
            ?? (
                EventBusProvider.IsConfigured switch
                {
                    true => EventBusProvider.Current,
                    false => null,
                }
            );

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
        return newFolders.Count;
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

        IEventBus? bus = eventBus
            ?? (
                EventBusProvider.IsConfigured switch
                {
                    true => EventBusProvider.Current,
                    false => null,
                }
            );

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

        IEventBus? bus = eventBus
            ?? (
                EventBusProvider.IsConfigured switch
                {
                    true => EventBusProvider.Current,
                    false => null,
                }
            );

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
