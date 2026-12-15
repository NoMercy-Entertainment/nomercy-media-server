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

namespace NoMercy.Database.Queries.Dashboard;

/// <summary>The name the server owner gave the server; without one, the machine name.</summary>
public sealed class ServerNameSetting(IDbContextFactory<AppDbContext> contextFactory)
{
    public const string Key = "serverName";

    public async Task<string> Read(CancellationToken ct)
    {
        await using AppDbContext context = await contextFactory.CreateDbContextAsync(ct);

        string? stored = await context
            .Configuration.AsNoTracking()
            .Where(row => row.Key == Key)
            .Select(row => row.Value)
            .FirstOrDefaultAsync(ct);

        return stored ?? Environment.MachineName;
    }
}
