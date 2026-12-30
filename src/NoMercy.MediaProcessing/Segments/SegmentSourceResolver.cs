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

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Database.Queries.Segments;
using NoMercy.Encoder.ContentAnalysis.Segments.Probes;
using NoMercy.MediaProcessing.Files.AudioTracks;
using NoMercy.Storage;

namespace NoMercy.MediaProcessing.Segments;

/// <summary>
/// Resolves each item's newest video file through its own library folder's
/// storage (VideoFile.HostFolder is relative to that folder). An HLS encode is
/// read per rendition: one audio playlist and one video variant from the master.
/// Folders on a non-local driver are skipped: FFmpeg needs a local path, and
/// staging would copy every whole episode.
/// </summary>
public sealed class SegmentSourceResolver(
    IDbContextFactory<MediaContext> contextFactory,
    IStorageFactory storageFactory,
    ILogger<SegmentSourceResolver> logger
) : ISegmentSourceResolver
{
    private const string LocalDriverType = "local";

    private sealed record Candidate(
        SegmentSourceFile File,
        IStorage Storage,
        string Path,
        IReadOnlyList<string> Languages,
        HlsMasterPlaylist? Master,
        List<(string Language, bool IsDefault)> Tracks
    );

    public async Task<List<ResolvedSegmentSource>> ResolveSeasonAsync(
        int seasonId,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        string? originalLanguage = await SegmentSourceQueries.SeasonLanguageAsync(
            context,
            seasonId,
            ct
        );
        List<SegmentSourceFile> newest = await NewestSeasonFilesAsync(context, seasonId, ct);
        List<Candidate> candidates = await CandidatesAsync(context, newest, ct);
        return [.. PlayableSources(candidates, originalLanguage)];
    }

    public async Task<ResolvedSegmentSource?> ResolveMovieAsync(int movieId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        string? originalLanguage = await SegmentSourceQueries.MovieLanguageAsync(
            context,
            movieId,
            ct
        );
        List<SegmentSourceFile> rows = await SegmentSourceQueries.MovieFilesAsync(
            context,
            movieId,
            ct
        );
        SegmentSourceFile? newest = rows.OrderByDescending(row => row.Id).FirstOrDefault();
        if (newest is null)
            return null;

        List<Candidate> candidates = await CandidatesAsync(context, [newest], ct);
        return PlayableSources(candidates, originalLanguage).FirstOrDefault();
    }

    private static IEnumerable<ResolvedSegmentSource> PlayableSources(
        List<Candidate> candidates,
        string? originalLanguage
    )
    {
        string? language = AudioLanguagePicker.Pick(
            originalLanguage,
            [.. candidates.Select(candidate => candidate.Languages)]
        );
        return candidates
            .Select(candidate => Resolve(candidate, language))
            .OfType<ResolvedSegmentSource>();
    }

    private static async Task<List<SegmentSourceFile>> NewestSeasonFilesAsync(
        MediaContext context,
        int seasonId,
        CancellationToken ct
    )
    {
        List<int> episodeIds = await SegmentSourceQueries.OrderedEpisodeIdsAsync(
            context,
            seasonId,
            ct
        );
        List<SegmentSourceFile> rows = await SegmentSourceQueries.EpisodeFilesAsync(
            context,
            episodeIds,
            ct
        );
        return NewestInEpisodeOrder(episodeIds, rows);
    }

    // Keep episode order in memory because SQLite does not support APPLY.
    private static List<SegmentSourceFile> NewestInEpisodeOrder(
        List<int> episodeIds,
        List<SegmentSourceFile> rows
    ) =>
        [
            .. episodeIds
                .Select(id =>
                    rows.Where(row => row.EpisodeId == id)
                        .OrderByDescending(row => row.Id)
                        .FirstOrDefault()
                )
                .OfType<SegmentSourceFile>(),
        ];

    private async Task<List<Candidate>> CandidatesAsync(
        MediaContext context,
        List<SegmentSourceFile> files,
        CancellationToken ct
    )
    {
        Dictionary<Ulid, Folder> folders = await FolderQueries.FindWithDriversAsync(
            context,
            FolderIds(files),
            ct
        );
        List<Ulid> fileIds = [.. files.Select(file => file.Id)];
        List<SegmentSourceTrack> tracks = await SegmentSourceQueries.AudioTracksAsync(
            context,
            fileIds,
            ct
        );
        return await StorageCandidatesAsync(files: files, folders: folders, tracks: tracks, ct: ct);
    }

    private async Task<List<Candidate>> StorageCandidatesAsync(
        List<SegmentSourceFile> files,
        Dictionary<Ulid, Folder> folders,
        List<SegmentSourceTrack> tracks,
        CancellationToken ct
    )
    {
        List<Candidate> candidates = [];
        foreach (SegmentSourceFile file in files)
        {
            Candidate? candidate = await CandidateAsync(
                file: file,
                storage: StorageFor(file, folders),
                tracks: tracks,
                ct: ct
            );
            if (candidate is not null)
                candidates.Add(candidate);
        }

        return candidates;
    }

    private static List<Ulid> FolderIds(List<SegmentSourceFile> files) =>
        [
            .. files
                .Select(file =>
                    Ulid.TryParse(file.Share, out Ulid id) switch
                    {
                        true => id,
                        false => Ulid.Empty,
                    }
                )
                .Where(id => id != Ulid.Empty)
                .Distinct(),
        ];

    private async Task<Candidate?> CandidateAsync(
        SegmentSourceFile file,
        IStorage? storage,
        List<SegmentSourceTrack> tracks,
        CancellationToken ct
    )
    {
        if (storage is null)
            return null;

        string path = storage.CombinePath(file.HostFolder, file.Filename.TrimStart('/'));
        if (!storage.Exists(path))
        {
            logger.LogDebug("Segment analysis: {Path} not found, skipped", path);
            return null;
        }

        List<(string Language, bool IsDefault)> fileTracks = TracksFor(file, tracks);
        HlsMasterPlaylist? master = null;
        if (path.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase))
            master = HlsMasterPlaylist.Parse(await storage.ReadAllTextAsync(path, ct));

        List<string> languages = master switch
        {
            null => [.. fileTracks.Select(track => track.Language)],
            _ => [.. master.Audio.Select(audio => audio.Language)],
        };
        return new(file, storage, path, languages, master, fileTracks);
    }

    private static List<(string Language, bool IsDefault)> TracksFor(
        SegmentSourceFile file,
        List<SegmentSourceTrack> tracks
    )
    {
        List<(string Language, bool IsDefault)> fileTracks =
        [
            .. tracks
                .Where(track => track.VideoFileId == file.Id)
                .OrderBy(track => track.Id)
                .Select(track => (track.Language, track.IsDefault)),
        ];
        return fileTracks.Count switch
        {
            0 => [.. StoredLanguages(file.Languages).Select(language => (language, false))],
            _ => fileTracks,
        };
    }

    private static ResolvedSegmentSource? Resolve(Candidate candidate, string? language)
    {
        SegmentSourceFile file = candidate.File;
        string folder = candidate.Storage.GetParent(candidate.Path) ?? string.Empty;

        if (candidate.Master is { } master)
        {
            if (master.VideoUris.Count == 0 || master.Audio.Count == 0)
                return null;

            HlsAudioRendition audio = master.Audio.FirstOrDefault(a =>
                AudioLanguagePicker.Same(a.Language, language)
            )
                ?? master.Audio.FirstOrDefault(a => a.IsDefault)
                ?? master.Audio[0];
            return new(
                file.EpisodeId,
                file.MovieId,
                new(
                    candidate.Storage,
                    candidate.Storage.CombinePath(folder, audio.Uri),
                    0,
                    candidate.Storage.CombinePath(folder, master.VideoUris[0])
                )
            )
            {
                ItemFolder = folder,
                DurationSeconds = StoredDuration.Seconds(file.Duration),
            };
        }

        SingleFileAudio audioStream = SingleFileAudio.Choose(candidate.Tracks, language);
        return new(
            file.EpisodeId,
            file.MovieId,
            new(
                candidate.Storage,
                candidate.Path,
                audioStream.Index,
                candidate.Path,
                audioStream.Language
            )
        )
        {
            ItemFolder = folder,
            DurationSeconds = StoredDuration.Seconds(file.Duration),
        };
    }

    /// <summary>VideoFile.Languages: a JSON array of the file's audio languages.</summary>
    internal static List<string> StoredLanguages(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return [];
        try
        {
            return
            [
                .. (JsonConvert.DeserializeObject<string[]>(json) ?? []).Where(l =>
                    !string.IsNullOrWhiteSpace(l)
                ),
            ];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private IStorage? StorageFor(SegmentSourceFile file, Dictionary<Ulid, Folder> folders)
    {
        if (
            !Ulid.TryParse(file.Share, out Ulid folderId)
            || !folders.TryGetValue(folderId, out Folder? folder)
        )
            return null;

        if (
            folder.Driver is not null
            && !string.Equals(
                folder.Driver.Type,
                LocalDriverType,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            logger.LogInformation(
                "Segment analysis: folder {Folder} uses the {Driver} driver; only local folders are analysed",
                folder.Path,
                folder.Driver.Type
            );
            return null;
        }

        return storageFactory.For(folder.Id, folder.DriverId, string.Empty);
    }
}
