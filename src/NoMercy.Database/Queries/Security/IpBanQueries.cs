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
using NoMercy.Database.Models.Security;

namespace NoMercy.Database.Queries.Security;

public static class IpBanQueries
{
    public static Task<List<IpBan>> ActiveAsync(
        MediaContext context,
        DateTime now,
        CancellationToken ct
    ) =>
        context
            .IpBans.AsNoTracking()
            .Where(ban => ban.ExpiresAt > now)
            .OrderByDescending(ban => ban.BannedAt)
            .ToListAsync(ct);

    public static Task<IpBan?> FindActiveAsync(
        MediaContext context,
        string address,
        DateTime now,
        CancellationToken ct
    ) =>
        context
            .IpBans.AsNoTracking()
            .FirstOrDefaultAsync(ban => ban.Address == address && ban.ExpiresAt > now, ct);

    public static Task<int?> PriorAsync(
        MediaContext context,
        string address,
        CancellationToken ct
    ) =>
        context
            .IpBans.AsNoTracking()
            .Where(ban => ban.Address == address)
            .MaxAsync(ban => (int?)ban.BanNumber, ct);

    public static async Task<IpBan> UpsertAsync(
        MediaContext context,
        IpBan ban,
        CancellationToken ct
    )
    {
        IpBan? existing = await context.IpBans.FirstOrDefaultAsync(
            row => row.Address == ban.Address,
            ct
        );

        if (existing is null)
        {
            context.IpBans.Add(ban);
            await context.SaveChangesAsync(ct);
            return ban;
        }

        existing.Reason = ban.Reason;
        existing.LastPath = ban.LastPath;
        existing.OffenceCount = ban.OffenceCount;
        existing.BanNumber = ban.BanNumber;
        existing.BannedAt = ban.BannedAt;
        existing.ExpiresAt = ban.ExpiresAt;
        existing.Manual = ban.Manual;

        await context.SaveChangesAsync(ct);
        return existing;
    }

    public static Task<int> RemoveAsync(
        MediaContext context,
        string address,
        CancellationToken ct
    ) => context.IpBans.Where(ban => ban.Address == address).ExecuteDeleteAsync(ct);

    public static Task<int> PurgeExpiredAsync(
        MediaContext context,
        DateTime cutoff,
        CancellationToken ct
    ) => context.IpBans.Where(ban => ban.ExpiresAt < cutoff).ExecuteDeleteAsync(ct);
}
