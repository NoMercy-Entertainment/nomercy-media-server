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

/// <summary>Writes to the inbox items.</summary>
public sealed class InboxEdits(IDbContextFactory<MediaContext> contextFactory)
{
    public static async Task AddDetectedItemAsync(
        MediaContext context,
        InboxItem item,
        CancellationToken ct
    )
    {
        context.InboxItems.Add(item);
        await context.SaveChangesAsync(ct);
    }

    public static async Task SaveRoutedItemAsync(
        MediaContext context,
        InboxItem item,
        CancellationToken ct
    )
    {
        if (context.Entry(item).State == EntityState.Detached)
            context.InboxItems.Add(item);

        await context.SaveChangesAsync(ct);
    }

    public const string DismissedStatus = "Dismissed";

    /// <summary>Marks the item dismissed. Returns false when no such item exists.</summary>
    public Task<bool> DismissAsync(Ulid id, CancellationToken ct = default) =>
        ChangeAsync(id, (_, row) => row.Status = DismissedStatus, ct);

    /// <summary>Deletes the item. Returns false when no such item exists.</summary>
    public Task<bool> DeleteAsync(Ulid id, CancellationToken ct = default) =>
        ChangeAsync(id, (context, row) => context.InboxItems.Remove(row), ct);

    private async Task<bool> ChangeAsync(
        Ulid id,
        Action<MediaContext, InboxItem> change,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        InboxItem? row = await context.InboxItems.FirstOrDefaultAsync(item => item.Id == id, ct);
        if (row is null)
            return false;

        change(context, row);
        await context.SaveChangesAsync(ct);
        return true;
    }
}
