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
using NoMercy.Database;
using NoMercy.Database.Models.Security;
using NoMercy.Database.Queries.Security;

namespace NoMercy.Data.Security;

// One row per address, not an audit trail: the question this table answers is
// "is this address banned, and until when". The history of what it did lives in
// the activity log.
public class IpBanRepository(IDbContextFactory<MediaContext> contextFactory) : IIpBanRepository
{
    public async Task<List<IpBan>> ActiveAsync(DateTime now, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await IpBanQueries.ActiveAsync(context, now, ct);
    }

    public async Task<IpBan?> FindActiveAsync(string address, DateTime now, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await IpBanQueries.FindActiveAsync(context, address, now, ct);
    }

    public async Task<int> PriorBanCountAsync(string address, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await IpBanQueries.PriorAsync(context, address, ct) ?? 0;
    }

    public async Task<IpBan> UpsertAsync(IpBan ban, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await IpBanQueries.UpsertAsync(context, ban, ct);
    }

    public async Task<bool> RemoveAsync(string address, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        int removed = await IpBanQueries.RemoveAsync(context, address, ct);

        return removed > 0;
    }

    public async Task<int> PurgeExpiredAsync(DateTime cutoff, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await IpBanQueries.PurgeExpiredAsync(context, cutoff, ct);
    }
}
