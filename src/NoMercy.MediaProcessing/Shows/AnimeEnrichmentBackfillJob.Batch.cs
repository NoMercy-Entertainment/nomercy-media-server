// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using NoMercy.Database;
using NoMercy.Database.Queries.Anime;
using NoMercy.MediaProcessing.Common;
using NoMercy.NmSystem.Extensions;

namespace NoMercy.MediaProcessing.Shows;

public partial class AnimeEnrichmentBackfillJob
{
    private static async Task<int?> SweepBatchAsync(
        AppDbContext appDb,
        string entityType,
        Func<int, Task<List<AnimeEnrichmentRow>>> rowsAfter,
        Func<AnimeEnrichmentRow, Task<bool>> enrich
    )
    {
        int cursor = await AnimeEnrichmentBackfillState.GetCursorAsync(
            appDb,
            entityType,
            CancellationToken.None
        );

        List<AnimeEnrichmentRow> rows = await rowsAfter(cursor);
        if (rows.Count == 0)
            return null;

        List<int> unanswered = await ReadUnansweredAsync(rows, enrich);
        if (unanswered.Count > 0)
            await AddUnansweredAsync(appDb, entityType, unanswered);

        await AnimeEnrichmentBackfillState.SetCursorAsync(
            appDb,
            entityType,
            rows[^1].Id,
            CancellationToken.None
        );
        return rows[^1].Id;
    }

    private static async Task<int?> RetryBatchAsync(
        AppDbContext appDb,
        string entityType,
        int? retriedAfter,
        Func<List<int>, Task<List<AnimeEnrichmentRow>>> rowsWithIds,
        Func<AnimeEnrichmentRow, Task<bool>> enrich
    )
    {
        List<int> unanswered = await AnimeEnrichmentBackfillState.GetUnansweredIdsAsync(
            appDb,
            entityType,
            CancellationToken.None
        );
        List<int> batch = unanswered.Where(id => id > (retriedAfter ?? 0)).Take(BatchSize).ToList();
        if (batch.Count == 0)
            return null;

        // Deleted or refiled titles are excluded by the retry query.
        List<AnimeEnrichmentRow> rows = await rowsWithIds(batch);
        HashSet<int> stillUnanswered = [.. await ReadUnansweredAsync(rows, enrich)];

        HashSet<int> tried = [.. batch];
        await AnimeEnrichmentBackfillState.SetUnansweredIdsAsync(
            appDb,
            entityType,
            unanswered.Where(id => !tried.Contains(id) || stillUnanswered.Contains(id)),
            CancellationToken.None
        );
        return batch[^1];
    }

    private static async Task<List<int>> ReadUnansweredAsync(
        List<AnimeEnrichmentRow> rows,
        Func<AnimeEnrichmentRow, Task<bool>> enrich
    )
    {
        List<int> unanswered = [];
        foreach (AnimeEnrichmentRow row in rows)
            if (!await enrich(row))
                unanswered.Add(row.Id);
        return unanswered;
    }

    private static async Task AddUnansweredAsync(
        AppDbContext appDb,
        string entityType,
        List<int> unanswered
    )
    {
        List<int> known = await AnimeEnrichmentBackfillState.GetUnansweredIdsAsync(
            appDb,
            entityType,
            CancellationToken.None
        );
        await AnimeEnrichmentBackfillState.SetUnansweredIdsAsync(
            appDb,
            entityType,
            [.. known, .. unanswered],
            CancellationToken.None
        );
    }

    private static async Task<bool> HasUnansweredTitlesAsync(AppDbContext appDb)
    {
        List<int> tv = await AnimeEnrichmentBackfillState.GetUnansweredIdsAsync(
            appDb,
            TvType,
            CancellationToken.None
        );
        List<int> movies = await AnimeEnrichmentBackfillState.GetUnansweredIdsAsync(
            appDb,
            MovieType,
            CancellationToken.None
        );
        return tv.Count > 0 || movies.Count > 0;
    }

    private Task<bool> EnrichTvAsync(AnimeEnrichmentRow row) =>
        _animeEnrichmentService!.EnrichTvAsync(
            row.Id,
            row.Title,
            row.Date.ParseYear(),
            OriginCountries.Parse(row.OriginCountry),
            false
        );

    private Task<bool> EnrichMovieAsync(AnimeEnrichmentRow row) =>
        _animeEnrichmentService!.EnrichMovieAsync(
            row.Id,
            row.Title,
            row.Date.ParseYear(),
            OriginCountries.Parse(row.OriginCountry),
            false
        );
}
