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
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Dto;
using NoMercy.NmSystem.Extensions;
using NoMercy.Storage;
using Serilog.Events;
using Logger = NoMercy.NmSystem.SystemCalls.Logger;

namespace NoMercy.MediaProcessing.Files;

public partial class FileManager
{
    private async Task MediaType(int id, Library library)
    {
        (Movie, Show, Type) = await fileRepository.MediaType(id, library);
    }

    private async Task<ConcurrentBag<MediaFolderExtend>> GetFiles(Library library, Folder folder)
    {
        IStorage folderStorage = storageFactory.For(folder.Id, folder.DriverId, string.Empty);
        string scanRoot = ResolveBackendPath(folderStorage, folder.Path);
        MediaScan mediaScan = new(folderStorage.Driver);

        int depth = library.Type switch
        {
            MediaTypes.MovieMediaType => 1,
            MediaTypes.TvMediaType or MediaTypes.AnimeMediaType => 2,
            _ => 0,
        };

        ConcurrentBag<MediaFolderExtend> folders = await mediaScan
            .EnableFileListing()
            .DisableRegexFilter()
            .FilterByMediaType(library.Type)
            .FilterByFileName(Filter)
            .Process(scanRoot, depth);

        await mediaScan.DisposeAsync();

        return folders;
    }

    private static string ResolveBackendPath(IStorage storage, string scopeRelativePath) =>
        storage.ResolveBackendPath(scopeRelativePath);

    private List<Folder> Paths(Library library, Movie? movie = null, Tv? show = null)
    {
        List<Folder> folders = [];
        string? folder = library.Type switch
        {
            MediaTypes.MovieMediaType => movie?.Folder?.Replace("/", ""),
            MediaTypes.TvMediaType or MediaTypes.AnimeMediaType => show?.Folder?.Replace("/", ""),
            _ => "",
        };

        if (folder == null)
        {
            Logger.App("Folder not set");
            return folders;
        }

        using MediaContext mediaContext = new();

        // Scope to the target library's folders only. The previous query
        // grabbed every FolderLibrary row system-wide, so a rescan of a movie
        // in an NFS library would also probe every S3 / WebDAV folder for
        // unrelated libraries — one flaky remote backend then threw on
        // Exists() and killed the whole job (retried up to maxAttempts).
        Folder[] rootFolders =
        [
            .. mediaContext
                .FolderLibrary.Where(fl => fl.LibraryId == library.Id)
                .Include(fl => fl.Folder)
                    .ThenInclude(fl => fl.Driver)
                .Select(f => f.Folder),
        ];

        LibraryRootFolders = rootFolders;

        foreach (Folder rootFolder in rootFolders)
        {
            IStorage folderStorage = StorageFor(rootFolder);

            // Whether the library's own root reads back, recorded from the same rows and
            // the same facade the resolution below uses. An empty result cannot say on
            // its own whether a title's media was deleted or the storage holding every
            // title went away, and those two need opposite handling downstream.
            if (TryExists(folderStorage, rootFolder.Path))
                AnyLibraryRootReadable = true;

            Folder? titleFolder = ResolveTitleFolder(folderStorage, rootFolder, folder);
            if (titleFolder is not null)
                folders.Add(titleFolder);
        }

        return folders;
    }

    /// <summary>
    /// Finds the folder under another title it is known by, and stores the folder found.
    /// </summary>
    private async Task<List<Folder>> PathsUnderAnotherKnownTitle(Library library)
    {
        bool isMovie = library.Type == MediaTypes.MovieMediaType;
        int? mediaId = isMovie switch
        {
            true => Movie?.Id,
            false => Show?.Id,
        };
        string? storedFolder = isMovie switch
        {
            true => Movie?.Folder,
            false => Show?.Folder,
        };
        if (mediaId is null || storedFolder is null)
            return [];

        if (
            await fileRepository.GetOtherKnownTitlesAsync(mediaId.Value, isMovie)
            is not { Count: > 0 } titles
        )
            return [];

        int year = (
            isMovie switch
            {
                true => Movie?.ReleaseDate,
                false => Show?.FirstAirDate,
            }
        ).ParseYear();
        string storedKey = storedFolder.Replace("/", "").NormalizeForComparison();

        IEnumerable<string> folderNames = titles
            .Select(title => string.Concat(title, ".(", year, ")").CleanFileName())
            .Where(name => name.NormalizeForComparison() is { Length: > 0 } key && key != storedKey)
            .DistinctBy(name => name.NormalizeForComparison());

        foreach (string folderName in folderNames)
        {
            List<Folder> found =
            [
                .. LibraryRootFolders
                    .Select(root => ResolveTitleFolder(StorageFor(root), root, folderName))
                    .OfType<Folder>(),
            ];
            if (found.Count == 0)
                continue;

            string newFolder = "/" + StorageFor(found[0]).GetName(found[0].Path);
            if (await fileRepository.IsFolderOfAnotherTitleAsync(mediaId.Value, isMovie, newFolder))
                continue;

            await fileRepository.UpdateTitleFolderAsync(mediaId.Value, isMovie, newFolder);
            if (isMovie)
                Movie!.Folder = newFolder;
            else
                Show!.Folder = newFolder;

            Logger.App(
                $"[FindFiles] {Type} id={mediaId}: stored folder '{storedFolder}' is not on disk, "
                    + $"found it as '{newFolder}' and stored that",
                LogEventLevel.Information
            );
            return found;
        }

        return [];
    }

    /// <summary>The folder called <paramref name="folderName"/> under a library root, or null.</summary>
    private static Folder? ResolveTitleFolder(
        IStorage folderStorage,
        Folder rootFolder,
        string folderName
    )
    {
        // Stay scope-relative (e.g. "Marvels/TV.Shows"): the facade and the scan
        // reject the absolute path GetFullPath would give.
        string path = folderStorage.CombinePath(rootFolder.Path, folderName);

        // A backend that fails to answer means "not in this folder", so one
        // transient S3 502 does not abort the rescan and retry the job.
        bool exists = TryExists(folderStorage, path);

        if (!exists)
        {
            // FindMatchingDirectory walks the raw driver: it takes the
            // driver-absolute root and returns a driver-absolute directory.
            string resolvedRoot = ResolveBackendPath(folderStorage, rootFolder.Path);
            string? match = TryFindMatchingDirectory(
                folderStorage.Driver,
                resolvedRoot,
                folderName
            );
            if (match != null)
            {
                // The hit is OS-separated and GetName splits on '/' only: without
                // the replace the whole path comes back and doubles below.
                path = folderStorage.CombinePath(
                    rootFolder.Path,
                    folderStorage.GetName(match.Replace('\\', '/'))
                );
                exists = TryExists(folderStorage, path);
            }
        }

        return exists switch
        {
            true => new()
            {
                Path = path,
                Id = rootFolder.Id,
                DriverId = rootFolder.DriverId,
                Driver = rootFolder.Driver,
            },
            false => null,
        };
    }

    /// <summary>
    /// Whether any path this title is already registered under still reads back.
    /// A rescan resolving nothing is a claim about the SCAN; this is the check that
    /// turns it into a claim about the MEDIA, and only that justifies a delete.
    /// </summary>
    private async Task<bool> RecordedMediaStillReadable(Library library) =>
        AnyRecordedPathReads(await RecordedLocationsAsync(library));

    private async Task<List<RecordedVideoFileLocation>> RecordedLocationsAsync(Library library) =>
        library.Type switch
        {
            MediaTypes.MovieMediaType =>
                await fileRepository.GetRecordedVideoFileLocationsByMovieIdAsync(Id),
            MediaTypes.TvMediaType or MediaTypes.AnimeMediaType =>
                await fileRepository.GetRecordedVideoFileLocationsByTvIdAsync(Show?.Id ?? Id),
            _ => [],
        } ?? [];

    /// <summary>Rebuilds a lost master whose HLS output is still on disk, so it never reads as lost media.</summary>
    private async Task<bool> RebuildMissingHlsMastersAsync(Library library)
    {
        HashSet<string> scannedNames = new(
            Files
                .SelectMany(folder => folder.Files ?? [])
                .Select(file => Path.GetFileName(file.Path)),
            StringComparer.OrdinalIgnoreCase
        );

        bool rebuilt = false;
        foreach (RecordedVideoFileLocation location in await RecordedLocationsAsync(library))
        {
            string masterName = location.Filename.TrimStart('/');
            if (
                !masterName.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase)
                || scannedNames.Contains(masterName)
            )
                continue;

            Folder? folder = ResolveRecordedFolder(location.Share);
            if (folder is null)
                continue;

            IStorage storage = StorageFor(folder);
            string masterPath = storage.CombinePath(location.HostFolder, location.Filename);
            if (TryExists(storage, masterPath) || !TryExists(storage, location.HostFolder))
                continue;

            List<IVideo> video;
            try
            {
                video = GetVideoHashList(storage, location.HostFolder);
            }
            catch (Exception ex)
            {
                Logger.App(
                    $"[FindFiles] {Type} id={Id}: could not list HLS output in '{location.HostFolder}': {ex.Message}",
                    LogEventLevel.Warning
                );
                continue;
            }

            if (video.Count == 0)
                continue;

            await RebuildHlsMasterFromDiskAsync(
                storage,
                location.HostFolder,
                location.Filename,
                video
            );
            rebuilt |= TryExists(storage, masterPath);
        }

        return rebuilt;
    }

    /// <summary>Whether a folder a removed record pointed at is still on disk.</summary>
    private async Task<bool> AnyRecordedHostFolderExists(Library library)
    {
        foreach (RecordedVideoFileLocation location in await RecordedLocationsAsync(library))
        {
            Folder? folder = ResolveRecordedFolder(location.Share);
            if (folder is not null && TryExists(StorageFor(folder), location.HostFolder))
                return true;
        }

        return false;
    }

    private bool AnyRecordedPathReads(IEnumerable<RecordedVideoFileLocation> recorded)
    {
        foreach (RecordedVideoFileLocation location in recorded)
        {
            Folder? folder = ResolveRecordedFolder(location.Share);
            if (folder is null)
                continue;

            IStorage storage = StorageFor(folder);
            string path = storage.CombinePath(location.HostFolder, location.Filename);

            if (TryExists(storage, path))
                return true;
        }

        return false;
    }

    /// <summary>
    /// The library root a registered file belongs to. <c>Share</c> holds a
    /// <c>Folders.Id</c>; rows written before that was reliable fall back to the
    /// library's first root, whose driver and scope root are the ones that matter.
    /// </summary>
    private Folder? ResolveRecordedFolder(string share) =>
        LibraryRootFolders.FirstOrDefault(rootFolder => rootFolder.Id.ToString() == share)
        ?? LibraryRootFolders.FirstOrDefault();

    private static bool TryExists(IStorage storage, string path)
    {
        try
        {
            return storage.Exists(path);
        }
        catch (Exception ex)
        {
            Logger.App(
                $"[FileManager.Paths] storage.Exists threw for '{path}' on driver {storage.Driver.GetType().Name}: {ex.Message}",
                LogEventLevel.Warning
            );
            return false;
        }
    }

    private static string? TryFindMatchingDirectory(
        IStorageDriver driver,
        string rootPath,
        string expectedFolderName
    )
    {
        try
        {
            return FileNameSanitizer.FindMatchingDirectory(driver, rootPath, expectedFolderName);
        }
        catch (Exception ex)
        {
            Logger.App(
                $"[FileManager.Paths] FindMatchingDirectory threw for root '{rootPath}' on driver {driver.GetType().Name}: {ex.Message}",
                LogEventLevel.Warning
            );
            return null;
        }
    }

    // A scan verifies completeness, not integrity, so it must not stream every
    // file's bytes over the network to hash them — that turned each rescan into a
    // full re-read of every playlist, subtitle, font, and (multi-megabyte) preview
    // sprite. Fingerprint the file by size + last-write time instead: two cheap
    // stats, no content read. The value still changes whenever the file changes,
    // which is all any consumer needs (only fonts.FileHash is read downstream, for
    // cache-busting), while a several-second sprite read collapses to a stat.
    private static string ComputeFileHash(IStorage storage, string filePath)
    {
        long size = storage.SizeOrZero(filePath);

        long modifiedTicks;
        try
        {
            modifiedTicks = storage.LastModified(filePath).UtcTicks;
        }
        catch
        {
            modifiedTicks = 0;
        }

        using SHA256 sha256 = SHA256.Create();
        byte[] hashBytes = sha256.ComputeHash(Encoding.UTF8.GetBytes($"{size}:{modifiedTicks}"));

        StringBuilder hashStringBuilder = new(64);

        foreach (byte b in hashBytes)
            hashStringBuilder.Append(b.ToString("x2"));
        return hashStringBuilder.ToString();
    }

    // Liberal subtitle filename matcher: 2-3 char language (ISO 639-1 or -3), arbitrary
    // type (alt, full, sign, song, sdh, forced, commentary, director, ...), 3-6 char
    // extension (vtt, ass, srt, ssa, sub, idx, sup, vob, webvtt).  Previously the regex
    // only matched 3-char lang + 3-4 char type + 3-char ext and the consumer methods
    // further filtered to type in (sign, song, full) — both combined silently dropped
    // every "alt" / "sdh" / "forced" subtitle file.
    [GeneratedRegex(
        @"(?<lang>[a-zA-Z]{2,3})\.(?<type>\w+)\.(?<ext>\w{3,6})$",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex SubtitleFileRegex();

    [GeneratedRegex(
        @"#xywh=\d+,\d+,(?<width>\d+),(?<height>\d+)",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex ImageDimensions();

    [GeneratedRegex(
        @"^video_(?<width>\d+)x(?<height>\d+)(?:_(?:SDR|HDR))?$",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex VideoDirectoryRegex();

    // Older encodes name the rendition dir `audio_<lang>` (no codec suffix);
    // newer ones `audio_<lang>_<codec>` (e.g. audio_jpn_aac). Match both — the
    // codec group is optional — or a rescan drops the audio group from the
    // rebuilt master and the title plays silent.
    [GeneratedRegex(
        @"^audio_(?<lang>[a-z]{2,3})(?:_(?<codec>\w+))?$",
        RegexOptions.None,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex AudioDirectoryRegex();
}
