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

    /// <summary>The device owned by <paramref name="userId"/> from now on, with its previous owner; null when forgotten.</summary>
    public async Task<(Device? Device, Guid? PreviousOwner)> ClaimAsync(
        string fingerprint,
        Guid userId,
        string deviceName,
        string deviceType,
        DateTime? authTime = null,
        string? sessionId = null
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        return await ResolveOwnedDeviceAsync(
            context,
            fingerprint,
            userId,
            deviceName,
            deviceType,
            authTime,
            sessionId
        );
    }

    public async Task RefreshPresenceAsync(Ulid deviceId)
    {
        DateTime now = DateTime.UtcNow;
        DateTime cutoff = now.AddMinutes(-5);
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        await context
            .Devices.Where(device =>
                device.Id == deviceId
                && device.OwnerUserId != null
                && (device.WsConnectedAt == null || device.WsConnectedAt <= cutoff)
            )
            .ExecuteUpdateAsync(device => device.SetProperty(d => d.WsConnectedAt, now));
    }

    /// <summary>Retires the unreachable rows an earlier identity of <paramref name="device"/> left; true when any was retired.</summary>
    public async Task<bool> RetireSupersededAsync(
        Device device,
        Guid ownerUserId,
        Func<Ulid, bool> isOnline
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        List<Device> candidates = await context
            .Devices.Where(SupersededCandidateFilter(device, ownerUserId))
            .ToListAsync();

        List<Device> retired = SelectSuperseded(candidates, isOnline);
        if (retired.Count == 0)
            return false;

        foreach (Device stale in retired)
            Retire(stale);

        await context.SaveChangesAsync();
        return true;
    }

    /// <summary>Stores the volume for every row carrying this client device id.</summary>
    public async Task SetVolumeAsync(string deviceId, int volumePercent)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        await context
            .Devices.Where(device => device.DeviceId == deviceId)
            .ExecuteUpdateAsync(device => device.SetProperty(x => x.VolumePercent, volumePercent));
    }

    /// <summary>Stores what a client device declared it can play. False when the device is unknown.</summary>
    public async Task<bool> SetCapabilitiesAsync(string deviceId, string capabilitiesJson)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        Device? device = await context.Devices.FirstOrDefaultAsync(d => d.DeviceId == deviceId);
        if (device is null)
            return false;

        device.CapabilitiesJson = capabilitiesJson;
        await context.SaveChangesAsync();
        return true;
    }

    /// <summary>The user's unacknowledged device-drop notices, marked acknowledged as they are read.</summary>
    public async Task<List<DeviceDropNotice>> TakePendingDropNoticesAsync(Guid userId)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        List<DeviceDropNotice> notices = await context
            .DeviceDropNotices.Where(notice => notice.UserId == userId && !notice.Acknowledged)
            .ToListAsync();

        foreach (DeviceDropNotice notice in notices)
            notice.Acknowledged = true;
        await context.SaveChangesAsync();

        return notices;
    }

    /// <summary>Rows with the same owner, type and picker name (<c>CustomName ?? Name</c>) as <paramref name="device"/>.</summary>
    /// <remarks>An expression, so the rule itself can be tested.</remarks>
    public static Expression<Func<Device, bool>> SupersededCandidateFilter(
        Device device,
        Guid ownerUserId
    )
    {
        string effectiveName = device.CustomName ?? device.Name;
        Ulid deviceId = device.Id;
        string deviceType = device.Type;

        return candidate =>
            candidate.Id != deviceId
            && candidate.OwnerUserId == ownerUserId
            && candidate.Type == deviceType
            && (candidate.CustomName ?? candidate.Name) == effectiveName
            && candidate.Fingerprint != null;
    }

    /// <summary>The candidates no longer reachable; a row still on the bus is a second, present device.</summary>
    public static List<Device> SelectSuperseded(
        IEnumerable<Device> candidates,
        Func<Ulid, bool> isOnline
    )
    {
        return [.. candidates.Where(candidate => !isOnline(candidate.Id))];
    }

    /// <summary>Takes a row out of the picker by clearing its fingerprint; name, volume and history stay.</summary>
    public static void Retire(Device device)
    {
        device.Fingerprint = null;
        device.IsActive = false;
    }

    /// <summary>The device row for a fingerprint, pinned to <paramref name="userId"/>; null when another account owns it.</summary>
    /// <remarks>Only the owner forgetting the device frees the id for another account to pair.</remarks>
    public static async Task<(Device? device, Guid? previousOwner)> ResolveOwnedDeviceAsync(
        MediaContext ctx,
        string fingerprint,
        Guid userId,
        string deviceName,
        string deviceType,
        DateTime? authTime = null,
        string? sessionId = null
    )
    {
        if (await ctx.IsRevokedAsync(userId, fingerprint, authTime, sessionId))
            return (null, null);

        Device? device = await FindByFingerprintAsync(ctx, fingerprint);
        Guid? previousOwner = device?.OwnerUserId;

        if (previousOwner is { } owner && owner != userId)
            return (null, previousOwner);

        if (device is null)
        {
            device = NewOwnedDevice(fingerprint, userId, deviceName, deviceType);
            ctx.Devices.Add(device);
        }
        else
            PinToOwner(device, fingerprint, userId, deviceType);

        device.WsConnectedAt = DateTime.UtcNow;
        device.IsActive = true;
        await ctx.SaveChangesAsync();
        return (device, previousOwner);
    }

    // DeviceId is globally unique; Fingerprint matches older rows. Not scoped by owner, so a moved device is found.
    private static Task<Device?> FindByFingerprintAsync(MediaContext ctx, string fingerprint) =>
        ctx.Devices.FirstOrDefaultAsync(d =>
            d.DeviceId == fingerprint || d.Fingerprint == fingerprint
        );

    private static Device NewOwnedDevice(
        string fingerprint,
        Guid userId,
        string deviceName,
        string deviceType
    ) =>
        new()
        {
            DeviceId = fingerprint,
            Fingerprint = fingerprint,
            OwnerUserId = userId,
            Name = deviceName,
            Type = deviceType,
            IsActive = true,
        };

    private static void PinToOwner(Device device, string fingerprint, Guid userId, string type)
    {
        device.Fingerprint = fingerprint;
        device.OwnerUserId = userId;
        if (string.IsNullOrEmpty(device.Type))
            device.Type = type;
    }

    private static void AnnounceChanged(Ulid deviceId) =>
        EventBusProvider.Announce(new DeviceChangedEvent { DeviceId = deviceId.ToString() });
}
