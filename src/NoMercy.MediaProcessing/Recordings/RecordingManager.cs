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
using System.Text.RegularExpressions;
using ImageMagick;
using Microsoft.Extensions.Logging;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Music;
using NoMercy.MediaProcessing.Artists;
using NoMercy.MediaProcessing.Common;
using NoMercy.MediaProcessing.Images;
using NoMercy.MediaProcessing.Jobs;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.MediaProcessing.Music;
using NoMercy.MediaProcessing.MusicGenres;
using NoMercy.NmSystem.Dto;
using NoMercy.NmSystem.Extensions;
using NoMercy.Providers.FanArt.Client;
using NoMercy.Providers.MusicBrainz.Models;
using NoMercy.Storage;
using NoMercy.Storage.Drivers.Local;

namespace NoMercy.MediaProcessing.Recordings;

public partial class RecordingManager(
    IRecordingRepository recordingRepository,
    IMusicGenreRepository musicGenreRepository,
    IArtistRepository artistRepository,
    IStorageDriver storageDriver,
    IStorageFactory storageFactory,
    ILogger<RecordingManager> logger,
    ITrackFileReader? fileReader = null
) : BaseManager, IRecordingManager
{
    private readonly ITrackFileReader _fileReader = fileReader ?? new TagLibTrackFileReader();

    /// <summary>Name prefix of a displaced occupant; such a copy never wins a match.</summary>
    internal const string RepairDisplacedPrefix = ".repair-displaced-";

    internal static bool IsRepairDisplaced(string pathOrName) =>
        Path.GetFileName(pathOrName.Replace('\\', '/'))
            .StartsWith(RepairDisplacedPrefix, StringComparison.Ordinal);

    /// <summary>The library-relative path the Picard layout gives a track, for a file extension.</summary>
    internal static string PicardTargetRelativePath(
        MusicBrainzReleaseAppends releaseAppends,
        MusicBrainzTrack trackAppends,
        string extension
    )
    {
        MusicNamingContext namingContext = MusicEncodeDispatcher.NamingContextFor(
            releaseAppends,
            trackAppends
        );
        return PicardNaming.Sanitize(
            $"{PicardNaming.BuildDirectory(namingContext)}/{PicardNaming.BuildFileName(namingContext)}{extension}"
        );
    }

    /// <summary>Whether a file already sits at the Picard target path of its track.</summary>
    internal static bool IsAtPicardTarget(
        string filePath,
        string libraryRoot,
        string targetRelativePath,
        StringComparison comparison
    )
    {
        if (
            !StoragePathHelpers.TryGetLibraryRelativeParts(
                filePath,
                libraryRoot,
                out string folder,
                out string filename
            )
        )
            return false;

        string relative = $"{folder.Trim('/')}/{filename.TrimStart('/')}".Trim('/');
        return string.Equals(relative, targetRelativePath.Trim('/'), comparison);
    }

    /// <summary>Whether a file of the release already sits at the Picard target of a track.</summary>
    internal static Func<MusicBrainzTrack, MediaFile, bool> AtPicardTarget(
        MusicBrainzReleaseAppends releaseAppends,
        IStorage storage,
        string libraryFolderPath
    )
    {
        string libraryRoot = FolderRootPath(storage, libraryFolderPath);
        StringComparison comparison = PathComparison(storage);
        return (track, file) =>
            IsAtPicardTarget(
                file.Path,
                libraryRoot,
                PicardTargetRelativePath(releaseAppends, track, Path.GetExtension(file.Path)),
                comparison
            );
    }

    // Scan order is random: the file at the track's Picard target wins, a displaced copy
    // never does, and the path breaks ties, so copies of one track pick alike every pass.
    internal static List<MediaFile> OrderCopies(
        IEnumerable<MediaFile> files,
        MusicBrainzTrack track,
        Func<MusicBrainzTrack, MediaFile, bool> atTarget
    ) =>
        [
            .. files
                .OrderBy(file => IsRepairDisplaced(file.Name))
                .ThenBy(file => !atTarget(track, file))
                .ThenBy(file => file.Path, StringComparer.Ordinal),
        ];

    // Local Windows paths ignore case; every other storage keeps it.
    internal static StringComparison PathComparison(IStorage storage) =>
        (storage is LocalStorage && OperatingSystem.IsWindows()) switch
        {
            true => StringComparison.OrdinalIgnoreCase,
            false => StringComparison.Ordinal,
        };

    public async Task<bool> Store(
        MusicBrainzReleaseAppends releaseAppends,
        MusicBrainzTrack musicBrainzTrack,
        MusicBrainzMedia musicBrainzMedia,
        Folder libraryFolder,
        MediaFolder mediaFolder,
        CoverArtImageManagerManager.CoverPalette? releaseCoverPalette
    )
    {
        logger.LogTrace(
            "Storing Recording: {Title} - {Position}-{Position2} {Title2}",
            [
                releaseAppends.Title,
                musicBrainzMedia.Position,
                musicBrainzTrack.Position,
                musicBrainzTrack.Title,
            ]
        );

        MediaScan mediaScan = new(storageDriver);
        ConcurrentBag<MediaFolderExtend> folders = await mediaScan
            .EnableFileListing()
            .FilterByMediaType("music")
            .Process(mediaFolder.Path, 1);

        string scanLibraryRoot = ResolveLibraryRoot(libraryFolder);
        Func<MusicBrainzTrack, MediaFile, bool> atTarget = AtPicardTarget(
            releaseAppends,
            storageFactory.For(libraryFolder.Id, libraryFolder.DriverId, string.Empty),
            libraryFolder.Path
        );

        List<MediaFile> candidates = OrderCopies(
            folders.SelectMany(folder => folder.Files ?? []),
            musicBrainzTrack,
            atTarget
        );

        foreach (MediaFile file in candidates)
        {
            MediaFile? mediaFile = FileMatch(
                file,
                releaseAppends,
                musicBrainzMedia,
                musicBrainzTrack.Position
            );
            if (mediaFile is null)
                continue;

            TagFile? tagFile = file.TagFile;
            if (tagFile == null || mediaFile.FFprobe == null)
            {
                logger.LogError("File not found: {Name}", file.Name);
                continue;
            }

            logger.LogTrace("Recording {Title} found", musicBrainzTrack.Title);

            await RelocateToPicardLayout(
                releaseAppends,
                musicBrainzTrack,
                mediaFile,
                libraryFolder,
                scanLibraryRoot
            );

            if (
                !StoragePathHelpers.TryGetLibraryRelativeParts(
                    mediaFile.Path,
                    scanLibraryRoot,
                    out string relativeFolder,
                    out string filename
                )
            )
            {
                logger.LogWarning(
                    "Skipping recording {Title}: '{Path}' does not resolve under library folder '{Root}'",
                    [musicBrainzTrack.Title, mediaFile.Path, libraryFolder.Path]
                );
                continue;
            }

            string path =
                StoragePathHelpers.GetParent(mediaFile.Path.Replace('\\', '/')) ?? string.Empty;

            string trackHostFolder = path.PathName();

            // Two rooted paths in one host folder: the shape an older import wrote.
            // With Filename it addresses nothing, so the row fails loudly.
            if (
                HostFolderPath.TrySplitAtSecondRoot(
                    trackHostFolder,
                    out string head,
                    out string tail
                )
            )
            {
                logger.LogError(
                    "Skipping recording {Title}: its host folder holds two rooted paths, '{First}' followed by '{Second}'",
                    [musicBrainzTrack.Title, head, tail]
                );
                continue;
            }

            Track insert = new()
            {
                Id = musicBrainzTrack.Id,
                Name = musicBrainzTrack.Title,
                Date =
                    releaseAppends.DateTime
                    ?? releaseAppends.ReleaseEvents?.FirstOrDefault()?.DateTime
                    ?? releaseAppends.MusicBrainzReleaseGroup?.FirstReleaseDate,
                DiscNumber = musicBrainzMedia.Position,
                TrackNumber = musicBrainzTrack.Position,

                Filename = filename,
                Quality = (int)
                    Math.Floor(
                        (
                            (double?)mediaFile.FFprobe?.Format.BitRate
                            ?? (double?)(tagFile!.Properties?.AudioBitrate * 1000)
                            ?? 0.0
                        ) / 1000.0
                    ),
                Duration = HmsRegex()
                    .Replace(
                        (
                            mediaFile.FFprobe?.Duration
                            ?? tagFile!.Properties?.Duration
                            ?? TimeSpan.Zero
                        ).ToString(@"hh\:mm\:ss"),
                        ""
                    ),

                FolderId = libraryFolder.Id,
                Folder = relativeFolder,
                HostFolder = trackHostFolder,

                Cover = releaseCoverPalette?.Url switch
                {
                    not null => $"/{releaseCoverPalette.Url.FileName()}",
                    _ => null,
                },
            };

            await recordingRepository.Store(insert);

            await LinkToRelease(musicBrainzTrack, releaseAppends);
            await LinkToLibrary(
                musicBrainzTrack,
                libraryFolder.FolderLibraries.FirstOrDefault()!.Library
            );

            List<MusicGenreTrack> genres =
                musicBrainzTrack
                    .Genres?.Select(genre => new MusicGenreTrack
                    {
                        TrackId = musicBrainzTrack.Id,
                        GenreId = genre.Id,
                    })
                    .ToList()
                ?? [];

            await musicGenreRepository.LinkToRecording(genres);

            new JobDispatcher().DispatchColorPaletteJob("track", insert.Id.ToString());

            logger.LogTrace("Recording {Title} stored", musicBrainzTrack.Title);

            return true;
        }

        return false;
    }

    private async Task LinkToRelease(
        MusicBrainzTrack musicBrainzTrack,
        MusicBrainzReleaseAppends releaseAppends
    )
    {
        logger.LogTrace(
            "Linking Recording to Artist: {Title} - {Title2}",
            [musicBrainzTrack.Title, releaseAppends.MusicBrainzReleaseGroup.Title]
        );

        foreach (ReleaseArtistCredit credit in releaseAppends.ArtistCredit)
        {
            ArtistTrack insert = new()
            {
                ArtistId = credit.MusicBrainzArtist.Id,
                TrackId = musicBrainzTrack.Id,
            };

            await recordingRepository.LinkToArtist(insert);
        }
    }

    private async Task LinkToRelease(Track track, MusicBrainzReleaseAppends releaseAppends)
    {
        logger.LogTrace("Linking Recording to Release: {Title}", releaseAppends.Title);

        AlbumTrack insert = new() { AlbumId = releaseAppends.Id, TrackId = track.Id };

        await recordingRepository.LinkToRelease(insert);
    }

    private async Task LinkToLibrary(MusicBrainzTrack track, Library library)
    {
        logger.LogTrace("Linking Recording to Library: {Title}", track.Title);

        LibraryTrack insert = new() { LibraryId = library.Id, TrackId = track.Id };

        await recordingRepository.LinkToLibrary(insert);
    }

    private async Task LinkToLibrary(Track track, Library library)
    {
        logger.LogTrace("Linking Recording to Library: {Title}", library.Title);

        LibraryTrack insert = new() { LibraryId = library.Id, TrackId = track.Id };

        await recordingRepository.LinkToLibrary(insert);
    }

    private MediaFile? FileMatch(
        MediaFile inputFile,
        MusicBrainzReleaseAppends musicBrainzRelease,
        MusicBrainzMedia musicBrainzMedia,
        int trackNumber
    )
    {
        bool hasMatch = FindTrackWithAlbumNumberByNumberPadded(
            inputFile,
            musicBrainzMedia,
            false,
            musicBrainzRelease.Media.Length,
            trackNumber,
            4
        );
        hasMatch = FindTrackWithAlbumNumberByNumberPadded(
            inputFile,
            musicBrainzMedia,
            hasMatch,
            musicBrainzRelease.Media.Length,
            trackNumber,
            3
        );
        hasMatch = FindTrackWithAlbumNumberByNumberPadded(
            inputFile,
            musicBrainzMedia,
            hasMatch,
            musicBrainzRelease.Media.Length,
            trackNumber
        );

        hasMatch = FindTrackWithoutAlbumNumberByNumberPadded(
            inputFile,
            musicBrainzMedia,
            hasMatch,
            musicBrainzRelease.Media.Length,
            trackNumber,
            4
        );
        hasMatch = FindTrackWithoutAlbumNumberByNumberPadded(
            inputFile,
            musicBrainzMedia,
            hasMatch,
            musicBrainzRelease.Media.Length,
            trackNumber,
            3
        );
        hasMatch = FindTrackWithoutAlbumNumberByNumberPadded(
            inputFile,
            musicBrainzMedia,
            hasMatch,
            musicBrainzRelease.Media.Length,
            trackNumber
        );

        if (!hasMatch)
            return null;
        return inputFile;
    }

    private bool FindTrackWithoutAlbumNumberByNumberPadded(
        MediaFile inputFile,
        MusicBrainzMedia musicBrainzMedia,
        bool hasMatch,
        int numberOfAlbums,
        int trackNumber,
        int padding = 2
    )
    {
        if (hasMatch)
            return true;
        if (numberOfAlbums > 1)
            return false;
        if (inputFile.Parsed is null)
            return false;

        string fileName = Path.GetFileName(inputFile.Parsed.FilePath)
            .RemoveDiacritics()
            .RemoveNonAlphaNumericCharacters()
            .ToLower();

        string matchNumber = $"{trackNumber.ToString().PadLeft(padding, '0')} ";
        if (musicBrainzMedia.Tracks.Length < trackNumber)
            return false;
        string matchString = musicBrainzMedia
            .Tracks[trackNumber - 1]
            .Title.RemoveDiacritics()
            .RemoveNonAlphaNumericCharacters()
            .ToLower()
            .Replace(".mp3", "");

        return fileName.StartsWith(matchNumber) && fileName.Contains(matchString);
    }

    private bool FindTrackWithAlbumNumberByNumberPadded(
        MediaFile inputFile,
        MusicBrainzMedia musicBrainzMedia,
        bool hasMatch,
        int numberOfAlbums,
        int trackNumber,
        int padding = 2
    )
    {
        if (hasMatch)
            return true;
        if (numberOfAlbums == 1)
            return false;
        if (inputFile.Parsed is null)
            return false;

        string fileName = Path.GetFileName(inputFile.Parsed.FilePath)
            .RemoveDiacritics()
            .RemoveNonAlphaNumericCharacters()
            .ToLower();

        string matchNumber =
            $"{musicBrainzMedia.Position}-{trackNumber.ToString().PadLeft(padding, '0')} ";
        if (musicBrainzMedia.Tracks.Length < trackNumber)
            return false;
        string matchString = musicBrainzMedia
            .Tracks[trackNumber - 1]
            .Title.RemoveDiacritics()
            .RemoveNonAlphaNumericCharacters()
            .ToLower()
            .Replace(".mp3", "");

        return fileName.StartsWith(matchNumber) && fileName.Contains(matchString);
    }

    private string ResolveLibraryRoot(Folder libraryFolder)
    {
        IStorage folderStorage = storageFactory.For(
            libraryFolder.Id,
            libraryFolder.DriverId,
            string.Empty
        );
        return FolderRootPath(folderStorage, libraryFolder.Path);
    }

    [GeneratedRegex("^00:", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex HmsRegex();

    [GeneratedRegex(
        @"[\(\[]\s*(feat|ft)\.?\s[^\)\]]*[\)\]]",
        RegexOptions.IgnoreCase,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex FeaturingClause();

    private const double LengthToleranceSeconds = 3;

    /// <summary>
    /// Whether a file's own content says it is this track: its title tag names the same
    /// song (case, accents, punctuation and a "feat." clause aside), or, with no title tag,
    /// its length is within 3 s of the track's. No title and no length confirms nothing.
    /// </summary>
    internal static bool ContentConfirmsTrack(
        string? fileTitle,
        TimeSpan fileDuration,
        string trackTitle,
        double trackSeconds
    )
    {
        if (!string.IsNullOrWhiteSpace(fileTitle))
            return ComparableTitle(fileTitle) == ComparableTitle(trackTitle);

        return fileDuration > TimeSpan.Zero
            && trackSeconds > 0
            && Math.Abs(fileDuration.TotalSeconds - trackSeconds) <= LengthToleranceSeconds;
    }

    // Title alone is not enough for an occupant: tracks like "Interlude" repeat on one album.
    private static bool OccupantHoldsTrack(TrackFileFacts occupant, MusicBrainzTrack track) =>
        ContentConfirmsTrack(occupant.Title, occupant.Duration, track.Title, track.Duration)
        && (
            occupant.Duration <= TimeSpan.Zero
            || track.Duration <= 0
            || Math.Abs(occupant.Duration.TotalSeconds - track.Duration) <= LengthToleranceSeconds
        );

    [GeneratedRegex("[^a-z0-9]", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex NotLetterOrDigit();

    private static string ComparableTitle(string title) =>
        NotLetterOrDigit()
            .Replace(
                FeaturingClause().Replace(title, "").RemoveDiacritics().ToLowerInvariant(),
                ""
            );

    /// <summary>
    /// Places the source file itself on the Picard layout, not just an encoder's
    /// output copy. <see cref="MusicEncodeDispatcher"/> only ever organizes an ENCODED
    /// file — a library with encoding turned off left every imported file sitting
    /// wherever it was scanned from, undoing the whole point of importing it. Reuses the
    /// same <see cref="PicardNaming"/> rules and the same <see cref="MusicEncodeDispatcher.NamingContextFor"/>
    /// so a file lands in the identical folder an encode of it would have used.
    /// A no-op when the file already sits at its target path.
    /// </summary>
    internal async Task RelocateToPicardLayout(
        MusicBrainzReleaseAppends releaseAppends,
        MusicBrainzTrack trackAppends,
        MediaFile mediaFile,
        Folder libraryFolder,
        string libraryRoot
    )
    {
        IStorage libraryStorage = storageFactory.For(
            libraryFolder.Id,
            libraryFolder.DriverId,
            string.Empty
        );

        // A local library hands out absolute host paths (FolderRootPath), so the file's own
        // path is the real move source even when the file sits outside the library root
        // (a manual import from a sibling or staging folder). Remote storage works in
        // library-relative paths only and keeps requiring the file to live under the root.
        bool localSource = libraryStorage is LocalStorage;
        bool withinLibrary = StoragePathHelpers.TryGetLibraryRelativeParts(
            mediaFile.Path,
            libraryRoot,
            out string currentRelativeFolder,
            out string currentFilename
        );

        if (!withinLibrary && !localSource)
        {
            logger.LogError(
                "Cannot organize {Track}: '{Path}' is outside the library root '{Root}' on a remote storage",
                trackAppends.Title,
                mediaFile.Path,
                libraryRoot
            );
            return;
        }

        // TryGetLibraryRelativeParts returns currentFilename with its OWN leading slash
        // (the same shape Track.Filename is stored in, e.g. "/01 Nebraska.mp3") — trimming
        // only the folder side still leaves a doubled separator at the join.
        string currentRelativePath =
            $"{currentRelativeFolder.Trim('/')}/{currentFilename.TrimStart('/')}".Trim('/');

        string targetRelativePath = PicardTargetRelativePath(
            releaseAppends,
            trackAppends,
            Path.GetExtension(mediaFile.Path)
        );

        StringComparison comparison = PathComparison(libraryStorage);
        string currentPlacement = localSource switch
        {
            true => mediaFile.Path.Replace('\\', '/'),
            false => currentRelativePath,
        };
        string targetPlacement = localSource switch
        {
            true => $"{libraryRoot.Replace('\\', '/').TrimEnd('/')}/{targetRelativePath}",
            false => targetRelativePath,
        };

        if (string.Equals(currentPlacement, targetPlacement, comparison))
            return;

        // The host stored the name with some characters replaced; a new move would only
        // produce the same name again on every later pass.
        if (PortableFileName.IsHostReplacedForm(targetPlacement, currentPlacement, comparison))
        {
            logger.LogWarning(
                "Leaving '{Path}' in place: the host stores it under a different name than the intended '{Intended}'",
                currentPlacement,
                targetPlacement
            );
            return;
        }

        // 2026-10-07: a repair trusted a wrong release match and renamed 24 files to fit
        // it — the file holding "Heavy" became "1-08 Hocus Pocus.mp3". The match decides
        // nothing on disk until the file's own content agrees with it.
        string? fileTitle = mediaFile
            .FFprobe?.Format.Tags?.FirstOrDefault(tag =>
                tag.Key.Equals("title", StringComparison.OrdinalIgnoreCase)
            )
            .Value;
        TimeSpan fileDuration = mediaFile.FFprobe?.Format.Duration ?? TimeSpan.Zero;
        if (
            !ContentConfirmsTrack(
                fileTitle,
                fileDuration,
                trackAppends.Title,
                trackAppends.Duration
            )
        )
        {
            logger.LogWarning(
                "Not organizing '{Path}' as {Track}: its own title ({FileTitle}) and length ({Duration}) do not confirm that track",
                currentRelativePath,
                trackAppends.Title,
                fileTitle ?? "none",
                fileDuration
            );
            return;
        }

        // storageFactory.For(...) scopes to the DRIVE root, not the library folder — the
        // same reason ResolveLibraryRoot resolves libraryFolder.Path through it rather than
        // treating the folder itself as the scope. MoveAsync validates its paths against
        // that same drive-rooted scope, so both sides need the folder's own path prefixed
        // back on, or a move lands one directory short of where relativeFolder says it did.
        // The source of a local move is the file's real absolute path: LocalStorage passes a
        // rooted path through unchanged and StoragePathGuard still validates it, so a source
        // outside the allowed root throws StoragePathNotAllowedException instead of moving.
        string scopedFrom = localSource switch
        {
            true => mediaFile.Path,
            false => $"{libraryFolder.Path.Trim('/')}/{currentRelativePath}".Trim('/'),
        };
        // A local root is absolute: trimming its leading slash made it relative to the
        // working folder (#736). Only remote storage takes the drive-relative form.
        string scopedTo = localSource switch
        {
            true => $"{libraryRoot.Replace('\\', '/').TrimEnd('/')}/{targetRelativePath}",
            false => $"{libraryFolder.Path.Trim('/')}/{targetRelativePath}".Trim('/'),
        };

        // Check the source BEFORE displacing an occupant of the target: a missing source
        // must never push an existing file out of its slot.
        if (!await libraryStorage.ExistsAsync(scopedFrom, CancellationToken.None))
        {
            logger.LogError(
                "Cannot organize {Track}: the source '{Path}' no longer exists",
                trackAppends.Title,
                mediaFile.Path
            );
            throw new FileNotFoundException(
                "The music import source no longer exists.",
                mediaFile.Path
            );
        }

        // A repair can be untangling a genuine swap — track A's real file already sits
        // where track B's file needs to land, and vice versa. MoveFile refuses to
        // overwrite, so a straight rename into an occupied slot throws. Side-stepping the
        // occupant into a disambiguated name in the same folder — rather than overwriting
        // it — keeps its bytes intact for the NEXT repair pass to re-fingerprint and place
        // correctly, once the slot it actually needs has, in turn, been vacated.
        string placedPath = $"{libraryRoot.TrimEnd('/')}/{targetRelativePath}";

        if (await libraryStorage.ExistsAsync(scopedTo, CancellationToken.None))
        {
            // A second copy of the same track: the occupant keeps the slot and the track
            // row. Moving it aside only makes the next pass swap the copies back.
            TrackFileFacts? occupant = await _fileReader.ReadAsync(
                libraryStorage.Driver,
                libraryStorage.ResolveBackendPath(scopedTo),
                CancellationToken.None
            );
            if (occupant is null)
            {
                logger.LogWarning(
                    "Leaving '{Path}' in place: the file at '{Occupant}' cannot be read, so it is not moved aside",
                    currentRelativePath,
                    targetRelativePath
                );
                return;
            }

            if (OccupantHoldsTrack(occupant, trackAppends))
            {
                logger.LogInformation(
                    "Leaving '{Path}' in place: '{Occupant}' already holds {Track}",
                    currentRelativePath,
                    targetRelativePath,
                    trackAppends.Title
                );
                mediaFile.Path = await ResolveStoredPath(
                    libraryStorage,
                    scopedTo,
                    placedPath,
                    comparison
                );
                return;
            }

            string displacedName =
                $"{RepairDisplacedPrefix}{Guid.NewGuid():N}{Path.GetExtension(scopedTo)}";
            string displaced = $"{StoragePathHelpers.GetParent(scopedTo)}/{displacedName}";
            try
            {
                await libraryStorage.MoveAsync(scopedTo, displaced, CancellationToken.None);
            }
            catch (Exception ex) when (IsWriteRefusal(ex))
            {
                LogLeftInPlace(currentRelativePath, trackAppends.Title, ex);
                return;
            }

            logger.LogInformation(
                "Displaced occupant of '{Path}' to '{Displaced}' to make room for {Track}",
                scopedTo,
                displaced,
                trackAppends.Title
            );

            await RepointTrackRows(
                placedPath,
                $"{StoragePathHelpers.GetParent(placedPath.Replace('\\', '/'))}/{displacedName}",
                libraryFolder,
                libraryRoot
            );
        }

        string sourcePath = mediaFile.Path;
        try
        {
            await libraryStorage.MoveAsync(scopedFrom, scopedTo, CancellationToken.None);
        }
        catch (Exception ex) when (IsWriteRefusal(ex))
        {
            LogLeftInPlace(currentRelativePath, trackAppends.Title, ex);
            return;
        }

        placedPath = await ResolveStoredPath(libraryStorage, scopedTo, placedPath, comparison);

        logger.LogInformation(
            "Organized {Track}: moved '{From}' to '{To}'",
            trackAppends.Title,
            localSource switch
            {
                true => mediaFile.Path,
                false => currentRelativePath,
            },
            targetRelativePath
        );

        mediaFile.Path = placedPath;
        await RepointTrackRows(sourcePath, placedPath, libraryFolder, libraryRoot);
    }

    // A read-only library (a Docker ":ro" volume, a read-only share) refuses the move.
    // A source or target folder that is gone is another failure and still throws.
    private static bool IsWriteRefusal(Exception exception) =>
        exception
            is UnauthorizedAccessException
                or IOException
                and not FileNotFoundException
                and not DirectoryNotFoundException;

    private void LogLeftInPlace(string path, string track, Exception refusal) =>
        logger.LogWarning(
            "Leaving '{Path}' in place as {Track}: the library refused the move ({Reason})",
            path,
            track,
            refusal.Message
        );

    // A host can store the moved file under a name with replaced characters. Rows must
    // address the stored name, and the next organize pass then leaves the file alone.
    private async Task<string> ResolveStoredPath(
        IStorage storage,
        string scopedTarget,
        string placedPath,
        StringComparison comparison
    )
    {
        string intendedName = StoragePathHelpers.GetName(scopedTarget);
        List<string> storedNames = [];
        await foreach (
            StorageEntry entry in storage.ListAsync(
                StoragePathHelpers.GetParent(scopedTarget) ?? string.Empty,
                null,
                false,
                CancellationToken.None
            )
        )
            if (!entry.IsDirectory)
                storedNames.Add(StoragePathHelpers.GetName(entry.Path));

        if (storedNames.Contains(intendedName, StringComparer.FromComparison(comparison)))
            return placedPath;

        string? storedName = storedNames.FirstOrDefault(name =>
            PortableFileName.IsHostReplacedForm(intendedName, name, comparison)
        );
        if (storedName is null)
            return placedPath;

        string storedPath =
            $"{StoragePathHelpers.GetParent(placedPath.Replace('\\', '/'))}/{storedName}";
        logger.LogWarning(
            "The host stored '{Intended}' as '{Stored}'; later organize passes leave it in place",
            placedPath,
            storedPath
        );
        return storedPath;
    }

    // A move leaves every Track row that still addresses the old name pointing at nothing.
    private async Task RepointTrackRows(
        string fromPath,
        string toPath,
        Folder libraryFolder,
        string libraryRoot
    )
    {
        if (
            !StoragePathHelpers.TryGetLibraryRelativeParts(
                toPath,
                libraryRoot,
                out string folder,
                out string filename
            )
        )
        {
            logger.LogWarning(
                "Track rows addressing '{From}' were not repointed: '{To}' does not resolve under '{Root}'",
                fromPath,
                toPath,
                libraryRoot
            );
            return;
        }

        string fromNormalized = fromPath.Replace('\\', '/');
        string fromHostFolder = (
            StoragePathHelpers.GetParent(fromNormalized) ?? string.Empty
        ).PathName();
        string toHostFolder = (
            StoragePathHelpers.GetParent(toPath.Replace('\\', '/')) ?? string.Empty
        ).PathName();

        int repointed = await recordingRepository.RepointTrackFile(
            fromHostFolder,
            "/" + StoragePathHelpers.GetName(fromNormalized),
            new(libraryFolder.Id, folder, toHostFolder, filename)
        );

        if (repointed > 0)
            logger.LogInformation(
                "Repointed {Count} track row(s) from '{From}' to '{To}'",
                repointed,
                fromPath,
                toPath
            );
    }

    public async Task Store(
        MusicBrainzReleaseAppends releaseAppends,
        MusicBrainzTrack trackAppends,
        MusicBrainzArtistAppends[] artistAppends,
        MediaFile mediaFile,
        Folder libraryFolder,
        CoverArtImageManagerManager.CoverPalette? releaseCoverPalette
    )
    {
        JobDispatcher jobDispatcher = new();
        logger.LogTrace("Recording {Title} found", releaseAppends.Title);

        string libraryRoot = ResolveLibraryRoot(libraryFolder);
        await RelocateToPicardLayout(
            releaseAppends,
            trackAppends,
            mediaFile,
            libraryFolder,
            libraryRoot
        );

        if (
            !StoragePathHelpers.TryGetLibraryRelativeParts(
                mediaFile.Path,
                libraryRoot,
                out string relativeFolder,
                out string filename
            )
        )
            throw new InvalidOperationException(
                $"Recording '{trackAppends.Title}' was not placed in the selected music library. The source '{mediaFile.Path}' is preserved; check its title and duration match before retrying."
            );

        string path =
            StoragePathHelpers.GetParent(mediaFile.Path.Replace('\\', '/')) ?? string.Empty;
        string trackHostFolder = path.PathName();
        if (HostFolderPath.TrySplitAtSecondRoot(trackHostFolder, out _, out _))
            throw new InvalidOperationException(
                $"Recording '{trackAppends.Title}' has an ambiguous source path and cannot be registered."
            );

        if (
            await recordingRepository.FileOwnedByOtherTrack(
                releaseAppends.Id,
                trackAppends.Id,
                trackHostFolder,
                filename
            )
        )
        {
            logger.LogWarning(
                "Not storing {Track}: '{File}' already belongs to another track of {Album}",
                trackAppends.Title,
                filename,
                releaseAppends.Title
            );
            return;
        }

        foreach (MusicBrainzArtistAppends artist in artistAppends)
        {
            try
            {
                CoverArtImageManagerManager.CoverPalette? coverPalette =
                    await FanArtImageManager.Add(artist.Id, true);

                if (coverPalette is not null)
                {
                    using MagickImage? downloadedImage = await FanArtImageClient.Download(
                        coverPalette.Url!
                    );
                }

                Artist artistEntity = new()
                {
                    Id = artist.Id,
                    Name = artist.Name,
                    Disambiguation = artist.Disambiguation,
                    Cover = coverPalette?.Url switch
                    {
                        not null => $"/{coverPalette.Url.FileName()}",
                        _ => null,
                    },
                    TitleSort = artist.SortName,
                    Country = artist.Country,
                    Year = artist.LifeSpan?.BeginDate?.Year,

                    FolderId = libraryFolder.Id,
                    Folder = relativeFolder,
                    HostFolder = (
                        StoragePathHelpers.GetParent(mediaFile.Path.Replace('\\', '/'))
                        ?? string.Empty
                    ).PathName(),

                    LibraryId = libraryFolder.FolderLibraries.FirstOrDefault()!.LibraryId,
                };

                await artistRepository.StoreAsync(artistEntity);
                jobDispatcher.DispatchJob<MusicMetadataJob>(artist);
            }
            catch (Exception e)
            {
                logger.LogError(e, "Failed to store recording artist metadata");
            }
        }

        Track insert = new()
        {
            Id = trackAppends.Id,
            Name = trackAppends.Title,
            Date =
                trackAppends.Recording.FirstReleaseDate
                ?? releaseAppends.DateTime
                ?? releaseAppends.ReleaseEvents?.FirstOrDefault()?.DateTime
                ?? releaseAppends.MusicBrainzReleaseGroup?.FirstReleaseDate,
            DiscNumber = mediaFile.Parsed?.DiscNumber ?? 0,
            TrackNumber = mediaFile.Parsed?.TrackNumber ?? 0,

            Filename = filename,
            Quality = (int)
                Math.Floor(
                    (
                        mediaFile.FFprobe?.Format.BitRate
                        ?? mediaFile.TagFile?.Properties?.AudioBitrate * 1000
                        ?? 0
                    ) / 1000.0
                ),
            Duration = HmsRegex()
                .Replace(
                    (
                        mediaFile.FFprobe?.Duration
                        ?? mediaFile.TagFile?.Properties?.Duration
                        ?? TimeSpan.Zero
                    ).ToString(@"hh\:mm\:ss"),
                    ""
                ),

            FolderId = libraryFolder.Id,
            Folder = relativeFolder,
            HostFolder = trackHostFolder,

            Cover = releaseCoverPalette?.Url switch
            {
                not null => $"/{releaseCoverPalette.Url.FileName()}",
                _ => null,
            },
        };

        await recordingRepository.Store(insert);

        await LinkToRelease(insert, releaseAppends);
        await LinkToLibrary(insert, libraryFolder.FolderLibraries.FirstOrDefault()!.Library);
        await LinkToArtist(insert, artistAppends);
        foreach (
            MusicBrainzGenreDetails musicBrainzGenreDetails in trackAppends.Genres
                ?? trackAppends.Recording.Genres
        )
        {
            MusicGenre musicGenre = new()
            {
                Id = musicBrainzGenreDetails.Id,
                Name = musicBrainzGenreDetails.Name,
            };
            await musicGenreRepository.Store(musicGenre);
        }
        List<MusicGenreTrack> genres =
        [
            .. (trackAppends.Genres ?? trackAppends.Recording.Genres).Select(
                genre => new MusicGenreTrack { TrackId = insert.Id, GenreId = genre.Id }
            ),
        ];

        if (genres.Count > 0)
            await musicGenreRepository.LinkToRecording(genres);

        logger.LogTrace("Recording {Title} stored", trackAppends.Title);
    }

    private async Task LinkToArtist(Track insert, MusicBrainzArtistAppends[] artistAppends)
    {
        foreach (MusicBrainzArtistAppends artist in artistAppends)
        {
            ArtistTrack link = new() { ArtistId = artist.Id, TrackId = insert.Id };
            await recordingRepository.LinkToArtist(link);
        }
    }
}
