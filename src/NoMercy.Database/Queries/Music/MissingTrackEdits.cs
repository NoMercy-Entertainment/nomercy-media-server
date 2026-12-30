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
using Microsoft.EntityFrameworkCore.Storage;
using NoMercy.Database.Maintenance;

namespace NoMercy.Database.Queries.Music;

public static class MissingTrackEdits
{
    internal const int BatchSize = 500;

    public static async Task<int> SetMissingTimeAsync(
        MediaContext context,
        IReadOnlyCollection<Guid> trackIds,
        DateTime? marker,
        CancellationToken ct
    )
    {
        int changed = 0;
        foreach (Guid[] batch in trackIds.Chunk(BatchSize))
        {
            IQueryable<Track> tracks = InBatch(context, batch);
            IQueryable<Track> changedTracks = marker switch
            {
                null => tracks.Where(track => track.MissingSince != null),
                _ => tracks.Where(track => track.MissingSince == null),
            };
            changed += await changedTracks.ExecuteUpdateAsync(
                setters => setters.SetProperty(track => track.MissingSince, marker),
                ct
            );
        }

        return changed;
    }

    public static async Task RemoveAsync(
        MediaContext context,
        List<Guid> trackIds,
        CancellationToken ct
    )
    {
        await using IDbContextTransaction transaction =
            await context.Database.BeginTransactionAsync(ct);

        await RestrictedChildren.ClearAsync(
            mediaContext: context,
            parentType: typeof(Track),
            parentIds: trackIds,
            cancellationToken: ct
        );
        foreach (Guid[] batch in trackIds.Chunk(BatchSize))
            await InBatch(context, batch).ExecuteDeleteAsync(ct);

        await transaction.CommitAsync(ct);
    }

    private static IQueryable<Track> InBatch(MediaContext context, Guid[] batch) =>
        context.Tracks.Where(track => batch.Contains(track.Id));
}
