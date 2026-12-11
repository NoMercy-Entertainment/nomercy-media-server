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

namespace NoMercy.Database.Queries.Progress;

/// <summary>Where a user stopped in a title.</summary>
public sealed class ProgressQueries(IDbContextFactory<MediaContext> contextFactory)
{
    /// <summary>
    /// The second the user stopped at in the movie, from the play the user made last; 0 when the
    /// user never played it.
    /// </summary>
    public async Task<int> MovieSeconds(Guid userId, int movieId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .UserData.AsNoTracking()
            .Where(row =>
                row.UserId == userId && row.MovieId == movieId && row.LastPlayedDate != null
            )
            .OrderByDescending(row => row.LastPlayedDate)
            .Select(row => row.Time ?? 0)
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>Where the user carries on in a show: the episodes in season order, the extras (season 0) last.</summary>
    public async Task<ResumePoint?> ShowResume(
        Guid userId,
        int tvId,
        int rolloverPercent,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        List<PlaylistFile> files = await context
            .VideoFiles.AsNoTracking()
            .Where(file => file.Episode!.TvId == tvId)
            .Select(file => new PlaylistFile(
                file.EpisodeId!.Value,
                file.Episode!.SeasonNumber,
                file.Episode.EpisodeNumber,
                file.Id,
                file.Duration,
                file.UserData.Where(data => data.UserId == userId && data.Type == "tv")
                    .OrderBy(data => data.Id)
                    .Select(data => data.Time)
                    .FirstOrDefault(),
                file.UserData.Where(data => data.UserId == userId && data.Type == "tv")
                    .OrderBy(data => data.Id)
                    .Select(data => data.LastPlayedDate)
                    .FirstOrDefault()
            ))
            .ToListAsync(ct);

        // Season 0 holds the extras: today's playlist puts them after the last season.
        IEnumerable<PlaylistFile> placed = files.Select(file =>
            file with
            {
                Place = file.Place switch
                {
                    0 => long.MaxValue,
                    _ => file.Place,
                },
            }
        );

        return ResumeRule.Pick(PlaylistFile.InOrder(placed), rolloverPercent);
    }

    private sealed record CollectionFile(
        int MovieId,
        DateTime? ReleaseDate,
        Ulid FileId,
        string? Duration,
        int? Seconds,
        string? PlayedAt
    );

    /// <summary>Where the user carries on in a collection: its movies by release date.</summary>
    public async Task<ResumePoint?> CollectionResume(
        Guid userId,
        int collectionId,
        int rolloverPercent,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        List<CollectionFile> files = await (
            from member in context.CollectionMovie.AsNoTracking()
            where member.CollectionId == collectionId
            join file in context.VideoFiles on member.MovieId equals file.MovieId
            where file.Folder != null
            select new CollectionFile(
                member.MovieId,
                member.Movie.ReleaseDate,
                file.Id,
                file.Duration,
                file.UserData.Where(data => data.UserId == userId && data.Type == "collection")
                    .OrderBy(data => data.Id)
                    .Select(data => data.Time)
                    .FirstOrDefault(),
                file.UserData.Where(data => data.UserId == userId && data.Type == "collection")
                    .OrderBy(data => data.Id)
                    .Select(data => data.LastPlayedDate)
                    .FirstOrDefault()
            )
        ).ToListAsync(ct);

        // A movie with no release date sorts first, as in today's playlist.
        IEnumerable<PlaylistFile> placed = files.Select(file => new PlaylistFile(
            file.MovieId,
            file.ReleaseDate?.Ticks ?? long.MinValue,
            file.MovieId,
            file.FileId,
            file.Duration,
            file.Seconds,
            file.PlayedAt
        ));

        return ResumeRule.Pick(PlaylistFile.InOrder(placed), rolloverPercent);
    }

    /// <summary>Where the user carries on in a special: its items in the special's own order.</summary>
    public async Task<ResumePoint?> SpecialResume(
        Guid userId,
        Ulid specialId,
        int rolloverPercent,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        // Today's playlist reads an episode's progress of any kind, and a movie's only when played as a special.
        List<PlaylistFile> files = await (
            from item in context.SpecialItems.AsNoTracking()
            where item.SpecialId == specialId
            from file in context.VideoFiles
            where
                file.Folder != null
                && (
                    (item.EpisodeId != null && file.EpisodeId == item.EpisodeId)
                    || (
                        item.EpisodeId == null
                        && item.MovieId != null
                        && file.MovieId == item.MovieId
                    )
                )
            select new PlaylistFile(
                item.EpisodeId ?? item.MovieId!.Value,
                item.Order,
                item.Id,
                file.Id,
                file.Duration,
                file.UserData.Where(data =>
                        data.UserId == userId && (item.EpisodeId != null || data.Type == "specials")
                    )
                    .OrderBy(data => data.Id)
                    .Select(data => data.Time)
                    .FirstOrDefault(),
                file.UserData.Where(data =>
                        data.UserId == userId && (item.EpisodeId != null || data.Type == "specials")
                    )
                    .OrderBy(data => data.Id)
                    .Select(data => data.LastPlayedDate)
                    .FirstOrDefault()
            )
        ).ToListAsync(ct);

        return ResumeRule.Pick(PlaylistFile.InOrder(files), rolloverPercent);
    }
}
