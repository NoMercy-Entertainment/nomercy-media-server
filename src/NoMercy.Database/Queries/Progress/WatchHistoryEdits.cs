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

/// <summary>The Seen button: marks a title watched and clears that mark again.</summary>
public sealed class WatchHistoryEdits(IDbContextFactory<MediaContext> contextFactory)
{
    /// <summary>
    /// Marks a title watched the way the Seen button does: adds a history row for every
    /// file that has none, and never touches the resume point. Returns the rows added;
    /// null when the type is not a movie or show, or the title does not exist.
    /// </summary>
    public async Task<int?> MarkSeenAsync(
        Guid userId,
        string type,
        int intId,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        if (type == MediaTypes.MovieMediaType)
            return await MarkMovieSeenAsync(context, userId, intId, ct);

        if (type is not (MediaTypes.TvMediaType or MediaTypes.AnimeMediaType))
            return null;

        return await MarkShowSeenAsync(context, userId, type, intId, ct);
    }

    private static async Task<int?> MarkMovieSeenAsync(
        MediaContext context,
        Guid userId,
        int movieId,
        CancellationToken ct
    )
    {
        Ulid? fileId = await context
            .VideoFiles.Where(file => file.MovieId == movieId)
            .OrderByDescending(file => file.Id)
            .Select(file => (Ulid?)file.Id)
            .FirstOrDefaultAsync(ct);
        if (fileId is null)
            return null;
        if (
            await context.WatchHistory.AnyAsync(
                row => row.UserId == userId && row.MovieId == movieId,
                ct
            )
        )
            return 0;

        context.WatchHistory.Add(
            new()
            {
                UserId = userId,
                VideoFileId = fileId.Value,
                Type = MediaTypes.MovieMediaType,
                MovieId = movieId,
            }
        );
        return await context.SaveChangesAsync(ct);
    }

    private static async Task<int?> MarkShowSeenAsync(
        MediaContext context,
        Guid userId,
        string type,
        int tvId,
        CancellationToken ct
    )
    {
        List<EpisodeFile> files = await context
            .VideoFiles.Where(file => file.EpisodeId != null && file.Episode!.TvId == tvId)
            .Select(file => new EpisodeFile(file.Id, file.EpisodeId!.Value))
            .ToListAsync(ct);
        if (files.Count == 0)
            return null;

        HashSet<int> watched = await WatchedEpisodeIdsAsync(context, userId, tvId, ct);

        foreach (
            IGrouping<int, EpisodeFile> episode in files
                .GroupBy(file => file.EpisodeId)
                .Where(group => !watched.Contains(group.Key))
        )
            context.WatchHistory.Add(
                new()
                {
                    UserId = userId,
                    VideoFileId = episode.Max(file => file.Id),
                    Type = type,
                    TvId = tvId,
                    EpisodeId = episode.Key,
                }
            );

        return await context.SaveChangesAsync(ct);
    }

    private static async Task<HashSet<int>> WatchedEpisodeIdsAsync(
        MediaContext context,
        Guid userId,
        int tvId,
        CancellationToken ct
    ) =>
        [
            .. await context
                .WatchHistory.Where(row =>
                    row.UserId == userId && row.TvId == tvId && row.EpisodeId != null
                )
                .Select(row => row.EpisodeId!.Value)
                .Distinct()
                .ToListAsync(ct),
        ];

    /// <summary>Removes every history row of a title for the user. Returns the rows removed.</summary>
    public async Task<int> ClearSeenAsync(
        Guid userId,
        string type,
        int? intId,
        Ulid? ulidId,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        IQueryable<WatchHistory>? rowsToClear = WatchHistoryTitle.Rows(
            context,
            userId,
            type,
            intId,
            ulidId
        );
        return rowsToClear switch
        {
            null => 0,
            _ => await rowsToClear.ExecuteDeleteAsync(ct),
        };
    }

    private sealed record EpisodeFile(Ulid Id, int EpisodeId);
}
