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

using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database.Models.Storage;

namespace NoMercy.Database.Queries.Storage;

/// <summary>One storage driver as the storage page lists it; the folders are counted, not loaded.</summary>
public sealed record DriverRow(
    Ulid Id,
    string Name,
    string Type,
    string? Config,
    int FolderCount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt
);

/// <summary>The storage drivers, read without loading their folders.</summary>
public sealed class DriverQueries(IDbContextFactory<MediaContext> contextFactory)
{
    public static readonly Expression<Func<Driver, DriverRow>> AsRow = driver => new DriverRow(
        driver.Id,
        driver.Name,
        driver.Type,
        driver.Config,
        driver.Folders.Count,
        driver.CreatedAt,
        driver.UpdatedAt
    );

    /// <summary>Every driver by name, then by id: the order the old driver list used.</summary>
    public async Task<List<DriverRow>> List(CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .Drivers.AsNoTracking()
            .OrderBy(driver => driver.Name)
            .ThenBy(driver => driver.Id)
            .Select(AsRow)
            .ToListAsync(ct);
    }

    public async Task<List<Driver>> AllWithFolders(CancellationToken ct = default)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .Drivers.AsNoTracking()
            .Include(d => d.Folders)
            .OrderBy(d => d.Name)
            .ThenBy(d => d.Id)
            .ToListAsync(ct);
    }

    public async Task<Driver?> ByIdWithFolders(Ulid id, CancellationToken ct = default)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .Drivers.AsNoTracking()
            .Include(d => d.Folders)
            .FirstOrDefaultAsync(d => d.Id == id, ct);
    }

    public async Task<bool> Exists(Ulid id, CancellationToken ct = default)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context.Drivers.AnyAsync(d => d.Id == id, ct);
    }

    public async Task<bool> NameExists(
        string name,
        Ulid? excludeId = null,
        CancellationToken ct = default
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context.Drivers.AnyAsync(
            d => d.Name == name && (excludeId == null || d.Id != excludeId.Value),
            ct
        );
    }

    public async Task<int> LibraryFolderCount(Ulid driverId, CancellationToken ct = default)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context.Folders.CountAsync(
            f => f.DriverId == driverId && f.FolderLibraries.Count > 0,
            ct
        );
    }

    public async Task<DriverRow?> Find(Ulid id, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .Drivers.AsNoTracking()
            .Where(driver => driver.Id == id)
            .Select(AsRow)
            .FirstOrDefaultAsync(ct);
    }
}
