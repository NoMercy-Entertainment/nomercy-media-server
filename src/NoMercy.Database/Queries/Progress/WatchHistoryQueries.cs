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
using NoMercy.Database.Models.Users;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Database.Queries.Progress;

/// <summary>Whether a user has watched a title, and how often.</summary>
public sealed class WatchHistoryQueries(IDbContextFactory<MediaContext> contextFactory)
{
    public async Task<WatchStatus> GetStatusAsync(
        Guid userId,
        string type,
        int? intId,
        Ulid? ulidId,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        IQueryable<WatchHistory>? query = WatchHistoryTitle.Rows(
            context,
            userId,
            type,
            intId,
            ulidId
        );
        if (query is null)
            return new(false, 0, null);

        List<WatchHistory> rows = await query.ToListAsync(ct);
        if (rows.Count == 0)
            return new(false, 0, null);

        DateTime lastWatchedAt = rows.Max(row => row.FinishedAt);
        if (type is not (MediaTypes.TvMediaType or MediaTypes.AnimeMediaType))
            return new(true, rows.Count, lastWatchedAt);

        List<int> episodeIds = await EpisodesWithFilesAsync(context, intId!.Value, ct);
        Dictionary<int, int> playsPerEpisode = rows.Where(row => row.EpisodeId is not null)
            .GroupBy(row => row.EpisodeId!.Value)
            .ToDictionary(group => group.Key, group => group.Count());
        int playCount = episodeIds.Count switch
        {
            0 => 0,
            _ => episodeIds.Min(id => playsPerEpisode.GetValueOrDefault(id)),
        };

        return new(playCount > 0, playCount, lastWatchedAt);
    }

    private static Task<List<int>> EpisodesWithFilesAsync(
        MediaContext context,
        int tvId,
        CancellationToken ct
    ) =>
        context
            .Episodes.AsNoTracking()
            .Where(episode => episode.TvId == tvId && episode.VideoFiles.Any())
            .Select(episode => episode.Id)
            .ToListAsync(ct);
}
