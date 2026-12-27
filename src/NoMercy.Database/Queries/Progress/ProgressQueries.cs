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
using NoMercy.Database.Viewers;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Database.Queries.Progress;

/// <summary>Where a user stopped in a title. Each read is one command, built from the playlist bricks.</summary>
public sealed class ProgressQueries(ViewerContexts contexts)
{
    /// <summary>The second the user stopped at in the movie, from the play made last; 0 when never played.</summary>
    public async Task<int> MovieSeconds(Guid userId, int movieId, CancellationToken ct)
    {
        await using MediaContext context = await contexts.Open(ct);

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
    ) => ResumeOf(userId, MediaTypes.TvMediaType, $"{tvId}", rollover, ct);

    /// <summary>Where the user carries on in a collection: its movies by release date.</summary>
    public Task<ResumePoint?> CollectionResume(
        Guid userId,
        int collectionId,
        int rollover,
        CancellationToken ct
    ) => ResumeOf(userId, MediaTypes.CollectionMediaType, $"{collectionId}", rollover, ct);

    /// <summary>Where the user carries on in a special: its items in the special's own order.</summary>
    public Task<ResumePoint?> SpecialResume(
        Guid userId,
        Ulid specialId,
        int rollover,
        CancellationToken ct
    ) => ResumeOf(userId, MediaTypes.SpecialMediaType, $"{specialId}", rollover, ct);

    /// <summary>The resume item of a title with many items; null for a movie or an unknown one.</summary>
    public async Task<ResumePoint?> ResumeOf(
        Guid userId,
        string type,
        string id,
        int rollover,
        CancellationToken ct
    ) => ResumeRule.Pick(await Entries(userId, type, id, ct), rollover);

    /// <summary>Where the user stopped in one item of such a title; null when the playlist lacks it.</summary>
    public async Task<ResumePoint?> StoppedIn(
        Guid userId,
        string type,
        string id,
        int itemId,
        int rollover,
        CancellationToken ct
    ) => ResumeRule.At(await Entries(userId, type, id, ct), itemId, rollover);

    private async Task<List<PlaylistEntry>> Entries(
        Guid userId,
        string type,
        string id,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contexts.Open(ct);
        if (PlaylistOf(context, userId, type, id) is not { } playlist)
            return [];

        return Playlist.InOrder(await playlist.AsNoTracking().ToListAsync(ct));
    }

    private static IQueryable<PlaylistFile>? PlaylistOf(
        MediaContext context,
        Guid userId,
        string type,
        string id
    ) =>
        type switch
        {
            MediaTypes.TvMediaType when int.TryParse(id, out int tvId) => context.ShowPlaylist(
                userId,
                tvId
            ),
            MediaTypes.CollectionMediaType when int.TryParse(id, out int collectionId) =>
                context.CollectionPlaylist(userId, collectionId),
            MediaTypes.SpecialMediaType when Ulid.TryParse(id, out Ulid specialId) =>
                context.SpecialPlaylist(userId, specialId),
            _ => null,
        };
}
