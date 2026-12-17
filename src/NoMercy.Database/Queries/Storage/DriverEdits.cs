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
using NoMercy.Database.Models.Storage;

namespace NoMercy.Database.Queries.Storage;

/// <summary>Writes of storage drivers: create, update and delete with the folders no library uses.</summary>
public sealed class DriverEdits(IDbContextFactory<MediaContext> contextFactory)
{
    public async Task<Driver> CreateAsync(Driver driver, CancellationToken ct = default)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        context.Drivers.Add(driver);
        await context.SaveChangesAsync(ct);
        return driver;
    }

    public async Task<Driver> UpdateAsync(Driver driver, CancellationToken ct = default)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        context.Drivers.Update(driver);
        await context.SaveChangesAsync(ct);
        return driver;
    }

    public async Task<int> DeleteAsync(Driver driver, CancellationToken ct = default)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        await context
            .Folders.Where(f => f.DriverId == driver.Id && f.FolderLibraries.Count == 0)
            .ExecuteDeleteAsync(ct);

        return await context.Drivers.Where(d => d.Id == driver.Id).ExecuteDeleteAsync(ct);
    }
}
