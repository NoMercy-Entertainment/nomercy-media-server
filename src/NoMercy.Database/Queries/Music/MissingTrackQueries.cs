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

namespace NoMercy.Database.Queries.Music;

public static class MissingTrackQueries
{
    public static async Task<HashSet<Guid>> UserHeldAsync(
        MediaContext context,
        IReadOnlyCollection<Guid> trackIds,
        CancellationToken ct
    )
    {
        HashSet<Guid> held = [];
        foreach (Guid[] batch in trackIds.Chunk(MissingTrackEdits.BatchSize))
        {
            held.UnionWith(
                await context
                    .PlaylistTrack.AsNoTracking()
                    .Where(link => batch.Contains(link.TrackId))
                    .Select(link => link.TrackId)
                    .ToListAsync(ct)
            );
            held.UnionWith(
                await context
                    .TrackUser.AsNoTracking()
                    .Where(link => batch.Contains(link.TrackId))
                    .Select(link => link.TrackId)
                    .ToListAsync(ct)
            );
        }

        return held;
    }
}
