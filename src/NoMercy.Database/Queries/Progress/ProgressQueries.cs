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

/// <summary>Where a user stopped in a title. Each read is one command, built from the playlist bricks.</summary>
public sealed class ProgressQueries(IDbContextFactory<MediaContext> contextFactory)
{
    /// <summary>The second the user stopped at in the movie, from the play made last; 0 when never played.</summary>
    public async Task<int> MovieSeconds(Guid userId, int movieId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .UserData.AsNoTracking()
            .PlayedBy(userId)
            .As(MediaTypes.MovieMediaType)
            .Where(play => play.MovieId == movieId && play.LastPlayedDate != null)
            .OrderByDescending(play => play.LastPlayedDate)
            .Select(play => play.Time ?? 0)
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
        IQueryable<UserData> plays = context.UserData.PlayedBy(userId).As(MediaTypes.TvMediaType);

        return await Pick(context.VideoFiles.OfShow(tvId).WithProgress(plays), rolloverPercent, ct);
    }

    /// <summary>Where the user carries on in a collection: its movies by release date.</summary>
    public async Task<ResumePoint?> CollectionResume(
        Guid userId,
        int collectionId,
        int rolloverPercent,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        IQueryable<UserData> plays = context
            .UserData.PlayedBy(userId)
            .As(MediaTypes.CollectionMediaType);

        return await Pick(
            context
                .VideoFiles.OfCollection(context.CollectionMovie, collectionId)
                .WithProgress(plays),
            rolloverPercent,
            ct
        );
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
        IQueryable<UserData> plays = context.UserData.PlayedBy(userId);

        // Today's playlist reads an episode's progress of any kind, and a movie's only when played as a special.
        return await Pick(
            context
                .VideoFiles.OfSpecialEpisodes(context.SpecialItems, specialId)
                .WithProgress(plays)
                .Concat(
                    context
                        .VideoFiles.OfSpecialMovies(context.SpecialItems, specialId)
                        .WithProgress(plays.As(MediaTypes.SpecialMediaType))
                ),
            rolloverPercent,
            ct
        );
    }

    private static async Task<ResumePoint?> Pick(
        IQueryable<PlaylistFile> files,
        int rolloverPercent,
        CancellationToken ct
    ) =>
        ResumeRule.Pick(
            Playlist.InOrder(await files.AsNoTracking().ToListAsync(ct)),
            rolloverPercent
        );
}
