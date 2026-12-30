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
using NoMercy.Database.Models.Media;

namespace NoMercy.Database.Queries.Encoder;

/// <summary>The encoder writes one history row per successful encode; the dashboard clears them.</summary>
public sealed class EncodingHistoryEdits(IDbContextFactory<MediaContext> contextFactory)
{
    public async Task AddAsync(EncodingHistory entry)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        await AddAsync(context, entry);
    }

    public static async Task AddAsync(
        MediaContext context,
        EncodingHistory entry,
        CancellationToken ct = default
    )
    {
        context.EncodingHistory.Add(entry);
        await context.SaveChangesAsync(ct);
    }

    public static void Detach(MediaContext context, EncodingHistory entry) =>
        context.Entry(entry).State = EntityState.Detached;

    public async Task<bool> DeleteAsync(Ulid id)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        EncodingHistory? existing = await context.EncodingHistory.FirstOrDefaultAsync(h =>
            h.Id == id
        );
        if (existing is null)
            return false;

        context.EncodingHistory.Remove(existing);
        await context.SaveChangesAsync();
        return true;
    }

    /// <summary>
    /// Bulk purge every row strictly older than <paramref name="olderThan"/>.
    /// Users clean up the dashboard view; the orchestrator keeps writing
    /// fresh rows. Returns the removed-row count so the API response can
    /// surface it.
    /// </summary>
    public async Task<int> DeleteOlderThanAsync(DateTime olderThan)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        return await context
            .EncodingHistory.Where(h => h.CreatedAt < olderThan)
            .ExecuteDeleteAsync();
    }

    public async Task<int> DeleteAllAsync()
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        return await context.EncodingHistory.ExecuteDeleteAsync();
    }
}
