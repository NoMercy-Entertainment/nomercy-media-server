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
using NoMercy.Database;
using NoMercy.Database.Models.Users;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Data.Repositories;

public class WatchHistoryRepository(IDbContextFactory<MediaContext> contextFactory)
    : IWatchHistoryRepository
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
        IQueryable<WatchHistory>? query = BuildQuery(context, userId, type, intId, ulidId);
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

    public async Task<int?> MarkSeenAsync(
        Guid userId,
        string type,
        int intId,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        if (type == MediaTypes.MovieMediaType)
        {
            Ulid? fileId = await context
                .VideoFiles.Where(file => file.MovieId == intId)
                .OrderByDescending(file => file.Id)
                .Select(file => (Ulid?)file.Id)
                .FirstOrDefaultAsync(ct);
            if (fileId is null)
                return null;
            if (await context.WatchHistory.AnyAsync(row => row.UserId == userId && row.MovieId == intId, ct))
                return 0;

            context.WatchHistory.Add(
                new()
                {
                    UserId = userId,
                    VideoFileId = fileId.Value,
                    Type = MediaTypes.MovieMediaType,
                    MovieId = intId,
                }
            );
            return await context.SaveChangesAsync(ct);
        }

        if (type is not (MediaTypes.TvMediaType or MediaTypes.AnimeMediaType))
            return null;

        List<EpisodeFile> files = await context
            .VideoFiles.Where(file => file.EpisodeId != null && file.Episode!.TvId == intId)
            .Select(file => new EpisodeFile(file.Id, file.EpisodeId!.Value))
            .ToListAsync(ct);
        if (files.Count == 0)
            return null;

        HashSet<int> watched = [.. await context
            .WatchHistory.Where(row => row.UserId == userId && row.TvId == intId && row.EpisodeId != null)
            .Select(row => row.EpisodeId!.Value)
            .Distinct()
            .ToListAsync(ct)];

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
                    TvId = intId,
                    EpisodeId = episode.Key,
                }
            );

        return await context.SaveChangesAsync(ct);
    }

    public async Task<int> ClearSeenAsync(
        Guid userId,
        string type,
        int? intId,
        Ulid? ulidId,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        IQueryable<WatchHistory>? query = BuildQuery(context, userId, type, intId, ulidId);
        return query switch
        {
            null => 0,
            _ => await query.ExecuteDeleteAsync(ct),
        };
    }

    private sealed record EpisodeFile(Ulid Id, int EpisodeId);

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

    private static IQueryable<WatchHistory>? BuildQuery(
        MediaContext context,
        Guid userId,
        string type,
        int? intId,
        Ulid? ulidId
    )
    {
        IQueryable<WatchHistory> query = context
            .WatchHistory.AsNoTracking()
            .Where(row => row.UserId == userId);

        return type switch
        {
            MediaTypes.MovieMediaType when intId is not null => query.Where(row =>
                row.MovieId == intId
            ),
            MediaTypes.TvMediaType or MediaTypes.AnimeMediaType when intId is not null =>
                query.Where(row => row.TvId == intId),
            MediaTypes.CollectionMediaType when intId is not null => query.Where(row =>
                row.CollectionId == intId
            ),
            MediaTypes.SpecialMediaType when ulidId is not null => query.Where(row =>
                row.SpecialId == ulidId
            ),
            _ => null,
        };
    }
}
