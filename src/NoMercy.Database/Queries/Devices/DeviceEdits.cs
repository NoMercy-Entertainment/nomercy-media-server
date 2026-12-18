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
using NoMercy.Database.Models.Users;
using NoMercy.Events;
using NoMercy.Events.Users;

namespace NoMercy.Database.Queries.Devices;

/// <summary>Writes to the devices table; each change is announced on the event bus.</summary>
public sealed class DeviceEdits(IDbContextFactory<MediaContext> contextFactory)
{
    public async Task AddDeviceAsync(Device device)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        await context.Devices.AddAsync(device);
        await context.SaveChangesAsync();
        AnnounceChanged(device.Id);
    }

    public async Task RevokeDeviceAsync(Device device, string? sessionId = null)
    {
        if (device.OwnerUserId is not { } owner)
            return;

        await using MediaContext context = await contextFactory.CreateDbContextAsync();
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
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        context.Devices.Remove(device);
        await context.SaveChangesAsync();
        AnnounceChanged(device.Id);
    }

    public async Task DeleteDeviceWithLogsAsync(Ulid deviceId)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        // ActivityLog.DeviceId → Device is configured with DeleteBehavior.Cascade
        // in MediaContext.OnModelCreating, so the DB removes dependent rows
        // atomically when the device row is deleted.  No app-level child sweep needed.
        await context.Devices.Where(d => d.Id == deviceId).ExecuteDeleteAsync();
        AnnounceChanged(deviceId);
    }

    public async Task DeleteActivityLogsByOwnerAsync(Guid ownerUserId)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        // Deletes ActivityLog rows whose Device is owned by the caller.
        // Does NOT delete the Device rows themselves — only clears the log history.
        //
        // Device is optional: a system event — an encode, a scheduled scan — has none, and
        // those belong to no user, so clearing one owner's history must leave them alone.
        await context
            .ActivityLogs.Where(log => log.Device != null && log.Device.OwnerUserId == ownerUserId)
            .ExecuteDeleteAsync();
    }

    public async Task DeleteAllActivityLogsAsync()
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        // Server-admin action: clear the entire device activity-log history.
        await context.ActivityLogs.ExecuteDeleteAsync();
    }

    public async Task RenameDeviceAsync(Ulid deviceId, string? customName)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        await context
            .Devices.Where(d => d.Id == deviceId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(d => d.CustomName, customName));
        AnnounceChanged(deviceId);
    }

    private static void AnnounceChanged(Ulid deviceId) =>
        EventBusProvider.Announce(new DeviceChangedEvent { DeviceId = deviceId.ToString() });
}
