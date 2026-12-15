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
using NoMercy.Database.Models.Users;
using NoMercy.Events;
using NoMercy.Events.Users;

namespace NoMercy.Data.Repositories;

public class DeviceRepository(MediaContext context) : IDeviceRepository
{
    public async Task<List<Device>> GetDevices()
    {
        return await context.Devices.Include(device => device.ActivityLogs).ToListAsync();
    }

    public async Task<List<Device>> GetListedDevices()
    {
        return await context
            .Devices.Include(device => device.ActivityLogs)
            .Where(DeviceStateRepository.IsListed)
            .ToListAsync();
    }

    public async Task AddDeviceAsync(Device device)
    {
        await context.Devices.AddAsync(device);
        await context.SaveChangesAsync();
        AnnounceChanged(device.Id);
    }

    private static void AnnounceChanged(Ulid deviceId) =>
        EventBusProvider.Announce(new DeviceChangedEvent { DeviceId = deviceId.ToString() });

    public async Task RevokeDeviceAsync(Device device, string? sessionId = null)
    {
        if (device.OwnerUserId is not { } owner)
            return;

        RevokedDevice? existing = await context.RevokedDevices.FirstOrDefaultAsync(r =>
            r.OwnerUserId == owner && r.DeviceId == device.DeviceId
        );
        if (existing is null)
            context.RevokedDevices.Add(
                new()
                {
                    DeviceId = device.DeviceId,
                    OwnerUserId = owner,
                    SessionId = sessionId,
                }
            );
        else
        {
            existing.RevokedAt = DateTime.UtcNow;
            existing.SessionId = sessionId;
        }

        await context.SaveChangesAsync();
    }

    public async Task DeleteDeviceAsync(Device device)
    {
        context.Devices.Remove(device);
        await context.SaveChangesAsync();
        AnnounceChanged(device.Id);
    }

    public async Task<Device?> GetOwnerDeviceAsync(Ulid deviceId, Guid ownerUserId)
    {
        return await context
            .Devices.AsNoTracking()
            .FirstOrDefaultAsync(d => d.Id == deviceId && d.OwnerUserId == ownerUserId);
    }

    public async Task<List<Device>> GetOwnerDevicesAsync(Guid ownerUserId)
    {
        return await context
            .Devices.AsNoTracking()
            .Where(d => d.OwnerUserId == ownerUserId)
            .ToListAsync();
    }

    public async Task DeleteDeviceWithLogsAsync(Ulid deviceId)
    {
        // ActivityLog.DeviceId → Device is configured with DeleteBehavior.Cascade
        // in MediaContext.OnModelCreating, so the DB removes dependent rows
        // atomically when the device row is deleted.  No app-level child sweep needed.
        await context.Devices.Where(d => d.Id == deviceId).ExecuteDeleteAsync();
        AnnounceChanged(deviceId);
    }

    public Task DeleteActivityLogsByOwnerAsync(Guid ownerUserId)
    {
        // Deletes ActivityLog rows whose Device is owned by the caller.
        // Does NOT delete the Device rows themselves — only clears the log history.
        //
        // Device is optional: a system event — an encode, a scheduled scan — has none, and
        // those belong to no user, so clearing one owner's history must leave them alone.
        return context
            .ActivityLogs.Where(log => log.Device != null && log.Device.OwnerUserId == ownerUserId)
            .ExecuteDeleteAsync();
    }

    public async Task<Device?> GetByIdAsync(Ulid deviceId)
    {
        return await context.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.Id == deviceId);
    }

    public async Task<List<Device>> GetAllAsync()
    {
        return await context.Devices.AsNoTracking().ToListAsync();
    }

    public Task DeleteAllActivityLogsAsync()
    {
        // Server-admin action: clear the entire device activity-log history.
        return context.ActivityLogs.ExecuteDeleteAsync();
    }

    public Task<Device?> GetByClientDeviceIdAsync(string deviceId)
    {
        return context.Devices.AsNoTracking().FirstOrDefaultAsync(d => d.DeviceId == deviceId);
    }

    public async Task RenameDeviceAsync(Ulid deviceId, string? customName)
    {
        await context
            .Devices.Where(d => d.Id == deviceId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(d => d.CustomName, customName));
        AnnounceChanged(deviceId);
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
