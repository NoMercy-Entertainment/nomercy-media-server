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
    public Task<ResumePoint?> ShowResume(
        Guid userId,
        int tvId,
        int rollover,
        CancellationToken ct
    ) => Resume(context => context.ShowPlaylist(userId, tvId), rollover, ct);

    /// <summary>Where the user carries on in a collection: its movies by release date.</summary>
    public Task<ResumePoint?> CollectionResume(
        Guid userId,
        int collectionId,
        int rollover,
        CancellationToken ct
    ) => Resume(context => context.CollectionPlaylist(userId, collectionId), rollover, ct);

    /// <summary>Where the user carries on in a special: its items in the special's own order.</summary>
    public Task<ResumePoint?> SpecialResume(
        Guid userId,
        Ulid specialId,
        int rollover,
        CancellationToken ct
    ) => Resume(context => context.SpecialPlaylist(userId, specialId), rollover, ct);

    // Past the rollover percent of the item played last, the next item starts fresh.
    private async Task<ResumePoint?> Resume(
        Func<MediaContext, IQueryable<PlaylistFile>> playlist,
        int rolloverPercent,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        List<PlaylistFile> files = await playlist(context).AsNoTracking().ToListAsync(ct);

        return ResumeRule.Pick(Playlist.InOrder(files), rolloverPercent);
    }
}
