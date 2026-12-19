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
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.Users;

namespace NoMercy.Database.Queries.Collections;

/// <summary>The collection writes behind the collection routes: like and watch list.</summary>
public sealed class CollectionEdits(IDbContextFactory<MediaContext> contextFactory)
{
    public async Task<bool> LikeAsync(
        int id,
        Guid userId,
        bool like,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        Collection? collection = await context
            .Collections.AsNoTracking()
            .Where(collection => collection.Id == id)
            .FirstOrDefaultAsync(ct);

        if (collection is null)
            return false;

        if (like)
        {
            await context
                .CollectionUser.Upsert(new(collection.Id, userId))
                .On(m => new { m.CollectionId, m.UserId })
                .WhenMatched(m => new() { CollectionId = m.CollectionId, UserId = m.UserId })
                .RunAsync();
        }
        else
        {
            CollectionUser? collectionUser = await context
                .CollectionUser.Where(collectionUser =>
                    collectionUser.CollectionId == collection.Id
                    && collectionUser.UserId.Equals(userId)
                )
                .FirstOrDefaultAsync(ct);

            if (collectionUser is not null)
                context.CollectionUser.Remove(collectionUser);

            await context.SaveChangesAsync(ct);
        }

        return true;
    }

    public async Task<bool> AddToWatchListAsync(
        int collectionId,
        Guid userId,
        bool add = true,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        Collection? collection = await context
            .Collections.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == collectionId, ct);

        if (collection is null)
            return false;

        if (add)
        {
            bool listed = await context.WatchListItems.AnyAsync(
                w => w.UserId == userId && w.CollectionId == collectionId,
                ct
            );

            if (!listed)
            {
                context.WatchListItems.Add(new() { UserId = userId, CollectionId = collectionId });
                await context.SaveChangesAsync(ct);
            }
        }
        else
        {
            await context
                .WatchListItems.Where(w => w.UserId == userId && w.CollectionId == collectionId)
                .ExecuteDeleteAsync(ct);
        }

        return true;
    }
}
