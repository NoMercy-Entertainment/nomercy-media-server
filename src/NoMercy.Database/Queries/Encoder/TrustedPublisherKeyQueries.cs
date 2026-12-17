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

/// <summary>Ed25519 publisher keys whose signed encoder profiles the server trusts.</summary>
public sealed class TrustedPublisherKeyQueries(IDbContextFactory<MediaContext> contextFactory)
{
    /// <summary>All trusted keys, oldest first.</summary>
    public async Task<List<TrustedPublisherKey>> GetAllAsync(CancellationToken ct = default)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .TrustedPublisherKeys.AsNoTracking()
            .OrderBy(k => k.AddedAt)
            .ToListAsync(ct);
    }

    public async Task<bool> ExistsAsync(string fingerprint, CancellationToken ct = default)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .TrustedPublisherKeys.AsNoTracking()
            .AnyAsync(k => k.Fingerprint == fingerprint, ct);
    }

    public async Task AddAsync(TrustedPublisherKey key, CancellationToken ct = default)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        context.TrustedPublisherKeys.Add(key);
        await context.SaveChangesAsync(ct);
    }

    /// <summary>Removes the key; false when no key has that fingerprint.</summary>
    public async Task<bool> DeleteAsync(string fingerprint, CancellationToken ct = default)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        int deleted = await context
            .TrustedPublisherKeys.Where(k => k.Fingerprint == fingerprint)
            .ExecuteDeleteAsync(ct);
        return deleted > 0;
    }
}
