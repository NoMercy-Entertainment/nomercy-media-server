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
using NoMercy.Database.Models.Users;

namespace NoMercy.Database.Queries.Devices;

/// <summary>Reads of the devices that signed in to this server.</summary>
public sealed class DeviceQueries(IDbContextFactory<MediaContext> contextFactory)
{
    /// <summary>A listed device still has its fingerprint; retiring a device clears it.</summary>
    public static readonly Expression<Func<Device, bool>> IsListed = device =>
        device.Fingerprint != null;

    public async Task<List<Device>> GetDevices()
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        return await context.Devices.Include(device => device.ActivityLogs).ToListAsync();
    }

    public async Task<List<Device>> GetListedDevices()
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        return await context
            .Devices.Include(device => device.ActivityLogs)
            .Where(IsListed)
            .ToListAsync();
    }

    public async Task<Guid?> GetOwnerAsync(Ulid deviceId)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        return await context
            .Devices.AsNoTracking()
            .Where(device => device.Id == deviceId)
            .Select(device => device.OwnerUserId)
            .FirstOrDefaultAsync();
    }

    /// <summary>The owner's devices a picker offers: rows that still carry a fingerprint.</summary>
    public async Task<List<Device>> GetListedDevicesAsync(Guid ownerUserId)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        return await context
            .Devices.AsNoTracking()
            .Where(device => device.OwnerUserId == ownerUserId)
            .Where(IsListed)
            .ToListAsync();
    }

    /// <summary>Every TV the user owns, connected or not; a retired row (no fingerprint) is left out.</summary>
    public async Task<List<Device>> GetOwnedTvsAsync(Guid ownerUserId)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        return await context
            .Devices.AsNoTracking()
            .Where(device =>
                device.OwnerUserId == ownerUserId
                && device.Type == "tv"
                && device.Fingerprint != null
            )
            .ToListAsync();
    }

    /// <summary>The device, when it exists and belongs to <paramref name="ownerUserId"/>.</summary>
    public async Task<Device?> GetOwnerDeviceAsync(Ulid deviceId, Guid ownerUserId)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        return await context
            .Devices.AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == deviceId && d.OwnerUserId == ownerUserId);
    }

    public async Task<List<Device>> GetOwnerDevicesAsync(Guid ownerUserId)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        return await context
            .Devices.AsNoTracking()
            .Where(d => d.OwnerUserId == ownerUserId)
            .ToListAsync();
    }

    public async Task<Device?> GetByIdAsync(Ulid deviceId)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        return await context.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.Id == deviceId);
    }

    public async Task<List<Device>> GetAllAsync()
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        return await context.Devices.AsNoTracking().ToListAsync();
    }

    public async Task<Device?> GetByClientDeviceIdAsync(string deviceId)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        return await context
            .Devices.AsNoTracking()
            .FirstOrDefaultAsync(d => d.DeviceId == deviceId);
    }

    public async Task<Device?> GetByClientOrRowIdAsync(string deviceId)
    {
        // The device hub lists a device by its row Ulid; older callers send the client device id.
        Device? device = await GetByClientDeviceIdAsync(deviceId);
        if (device is null && Ulid.TryParse(deviceId, out Ulid rowId))
            device = await GetByIdAsync(rowId);
        return device;
    }

    public async Task<Device?> GetOwnedDeviceAsync(string deviceId, Guid ownerUserId, string type)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        // Owner and type are in both queries, so another device whose client id equals
        // this device's row id can never shadow it.
        IQueryable<Device> owned = context
            .Devices.AsNoTracking()
            .Where(d => d.OwnerUserId == ownerUserId && d.Type == type);

        Device? device = await owned.FirstOrDefaultAsync(d => d.DeviceId == deviceId);
        if (device is null && Ulid.TryParse(deviceId, out Ulid rowId))
            device = await owned.FirstOrDefaultAsync(d => d.Id == rowId);
        return device;
    }
}
