// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;

namespace NoMercy.Database.Queries.Segments;

public static class SegmentAnalysisQueries
{
    public static Task<int?> FindEncodedEpisodeSeasonAsync(
        MediaContext context,
        int episodeId,
        CancellationToken ct
    ) =>
        context
            .Episodes.AsNoTracking()
            .Where(episode => episode.Id == episodeId && episode.VideoFiles.Any())
            .Select<Episode, int?>(episode => episode.SeasonId)
            .FirstOrDefaultAsync(ct);

    public static Task<string?> FindEncodedMovieTitleAsync(
        MediaContext context,
        int movieId,
        CancellationToken ct
    ) =>
        context
            .Movies.AsNoTracking()
            .Where(movie => movie.Id == movieId && movie.VideoFiles.Any())
            .Select(movie => movie.Title)
            .FirstOrDefaultAsync(ct);

    public static async Task<Dictionary<int, string>> SeasonTitlesAsync(
        MediaContext context,
        IReadOnlyList<int> seasonIds,
        CancellationToken ct
    )
    {
        var rows = await context
            .Seasons.AsNoTracking()
            .Where(season => seasonIds.Contains(season.Id))
            .Select(season => new
            {
                season.Id,
                Show = season.Tv.Title,
                season.SeasonNumber,
            })
            .ToListAsync(ct);
        return rows.ToDictionary(row => row.Id, row => $"{row.Show}, season {row.SeasonNumber}");
    }
}
