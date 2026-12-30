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

using System.Globalization;
using System.Numerics;
using Microsoft.EntityFrameworkCore;

namespace NoMercy.Database.Queries.Settings;

/// <summary>Reads server-wide settings in the Configuration table.</summary>
public sealed class ServerConfigurationQueries(IDbContextFactory<AppDbContext> contextFactory)
{
    public async Task<string?> GetValueAsync(string key, CancellationToken ct = default)
    {
        await using AppDbContext context = await contextFactory.CreateDbContextAsync(ct);
        return await GetValueAsync(context, key, ct);
    }

    public static Task<string?> GetValueAsync(
        AppDbContext context,
        string key,
        CancellationToken ct
    ) =>
        context
            .Configuration.AsNoTracking()
            .Where(row => row.Key == key)
            .Select(row => row.Value)
            .FirstOrDefaultAsync(ct);

    public static async Task<bool> IsEnabledAsync(
        AppDbContext context,
        string key,
        CancellationToken ct
    ) => await GetValueAsync(context, key, ct) == "true";

    public static async Task<TNumber> GetNumberAsync<TNumber>(
        AppDbContext context,
        string key,
        TNumber fallback,
        CancellationToken ct
    )
        where TNumber : IBinaryInteger<TNumber>
    {
        string? value = await GetValueAsync(context, key, ct);
        return value switch
        {
            null => fallback,
            _ => TNumber.Parse(value, CultureInfo.CurrentCulture),
        };
    }
}
