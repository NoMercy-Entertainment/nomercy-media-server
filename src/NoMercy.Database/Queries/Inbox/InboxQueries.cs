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
using NoMercy.Database.Models.Libraries;

namespace NoMercy.Database.Queries.Inbox;

/// <summary>The inbox items, read.</summary>
public sealed class InboxQueries(IDbContextFactory<MediaContext> contextFactory)
{
    public static Task<HashSet<string>> TrackedSourcePathsAsync(
        MediaContext context,
        CancellationToken ct
    ) =>
        context
            .InboxItems.AsNoTracking()
            .Select(item => item.SourcePath)
            .ToHashSetAsync(StringComparer.OrdinalIgnoreCase, ct);

    public async Task<List<InboxItem>> GetAllAsync(string? status, CancellationToken ct = default)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        IQueryable<InboxItem> query = context.InboxItems.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(item => item.Status == status);

        return await query
            .OrderByDescending(item => item.CreatedAt)
            .ThenByDescending(item => item.Id)
            .ToListAsync(ct);
    }

    public async Task<InboxItem?> GetByIdAsync(Ulid id, CancellationToken ct = default)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .InboxItems.AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == id, ct);
    }
}
