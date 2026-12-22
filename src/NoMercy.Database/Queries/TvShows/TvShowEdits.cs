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

using FlexLabs.EntityFrameworkCore.Upsert;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Models.Users;

namespace NoMercy.Database.Queries.TvShows;

/// <summary>The show writes behind the tv routes: like and watch list.</summary>
public sealed class TvShowEdits(IDbContextFactory<MediaContext> contextFactory)
{
    public async Task<bool> LikeAsync(
        int tvId,
        Guid userId,
        bool like,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        TvUser? tvUser = await context.TvUser.FirstOrDefaultAsync(
            tu => tu.TvId == tvId && tu.UserId == userId,
            ct
        );

        if (like)
        {
            await context
                .TvUser.Upsert(new(tvId, userId))
                .On(m => new { m.TvId, m.UserId })
                .WhenMatched(m => new() { TvId = m.TvId, UserId = m.UserId })
                .RunAsync();
        }
        else if (tvUser != null)
        {
            context.TvUser.Remove(tvUser);
            await context.SaveChangesAsync(ct);
        }

        return true;
    }

    public async Task<bool> AddToWatchListAsync(
        int tvId,
        Guid userId,
        bool add = true,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        Tv? tv = await context.Tvs.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tvId, ct);

        if (tv is null)
            return false;

        if (add)
        {
            bool listed = await context.WatchListItems.AnyAsync(
                w => w.UserId == userId && w.TvId == tvId,
                ct
            );

            if (!listed)
            {
                context.WatchListItems.Add(new() { UserId = userId, TvId = tvId });
                await context.SaveChangesAsync(ct);
            }
        }
        else
        {
            await context
                .WatchListItems.Where(w => w.UserId == userId && w.TvId == tvId)
                .ExecuteDeleteAsync(ct);
        }

        return true;
    }
}
