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
}
