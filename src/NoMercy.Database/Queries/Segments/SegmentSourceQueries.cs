// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Queries.Shared;

namespace NoMercy.Database.Queries.Segments;

public static class SegmentSourceQueries
{
    private static readonly Expression<Func<VideoFile, SegmentSourceFile>> SourceFile =
        file => new SegmentSourceFile
        {
            Id = file.Id,
            EpisodeId = file.EpisodeId,
            MovieId = file.MovieId,
            Share = file.Share,
            HostFolder = file.HostFolder,
            Filename = file.Filename,
            Languages = file.Languages,
            Duration = file.Duration,
        };

    public static Task<string?> SeasonLanguageAsync(
        MediaContext context,
        int seasonId,
        CancellationToken ct
    ) =>
        context
            .Seasons.AsNoTracking()
            .Where(season => season.Id == seasonId)
            .Select(season => season.Tv.OriginalLanguage)
            .FirstOrDefaultAsync(ct);

    public static Task<List<int>> OrderedEpisodeIdsAsync(
        MediaContext context,
        int seasonId,
        CancellationToken ct
    ) =>
        context
            .Episodes.AsNoTracking()
            .Where(episode => episode.SeasonId == seasonId)
            .OrderBy(episode => episode.EpisodeNumber)
            .Select(episode => episode.Id)
            .ToListAsync(ct);

    public static Task<string?> MovieLanguageAsync(
        MediaContext context,
        int movieId,
        CancellationToken ct
    ) =>
        context
            .Movies.AsNoTracking()
            .Where(movie => movie.Id == movieId)
            .Select(movie => movie.OriginalLanguage)
            .FirstOrDefaultAsync(ct);

    public static Task<List<SegmentSourceFile>> EpisodeFilesAsync(
        MediaContext context,
        IReadOnlyList<int> episodeIds,
        CancellationToken ct
    ) =>
        context
            .VideoFiles.AsNoTracking()
            .ForEpisodeIds(episodeIds)
            .Select(SourceFile)
            .ToListAsync(ct);

    public static Task<List<SegmentSourceFile>> MovieFilesAsync(
        MediaContext context,
        int movieId,
        CancellationToken ct
    ) => context.VideoFiles.AsNoTracking().ForMovieId(movieId).Select(SourceFile).ToListAsync(ct);

    public static Task<List<SegmentSourceTrack>> AudioTracksAsync(
        MediaContext context,
        IReadOnlyList<Ulid> fileIds,
        CancellationToken ct
    ) =>
        context
            .VideoFileAudioTracks.AsNoTracking()
            .Where(track => fileIds.Contains(track.VideoFileId))
            .Select(track => new SegmentSourceTrack
            {
                VideoFileId = track.VideoFileId,
                Id = track.Id,
                Language = track.Language,
                IsDefault = track.IsDefault,
            })
            .ToListAsync(ct);
}
