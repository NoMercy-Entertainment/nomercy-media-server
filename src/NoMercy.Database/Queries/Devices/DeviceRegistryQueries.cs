// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;

namespace NoMercy.Database.Queries.Devices;

public static class DeviceRegistryQueries
{
    public static Task<Device?> TrackedAsync(MediaContext context, string deviceId) =>
        context.Devices.FirstOrDefaultAsync(device => device.DeviceId == deviceId);

    public static void Add(MediaContext context, Device row) => context.Devices.Add(row);

    public static Task<int> SeenAsync(MediaContext context, string deviceId, DateTimeOffset at) =>
        context
            .Devices.Where(device => device.DeviceId == deviceId)
            .ExecuteUpdateAsync(set => set.SetProperty(device => device.LastSeen, at.UtcDateTime));

    public static Task<Device?> FindAsync(MediaContext context, string deviceId) =>
        context.Devices.AsNoTracking().FirstOrDefaultAsync(device => device.DeviceId == deviceId);

    public static Task<List<Device>> ByOwnerAsync(MediaContext context, Guid ownerId) =>
        context.Devices.AsNoTracking().Where(device => device.OwnerUserId == ownerId).ToListAsync();

    public static Task<List<Device>> OwnedAsync(MediaContext context) =>
        context.Devices.AsNoTracking().Where(device => device.OwnerUserId != null).ToListAsync();

    public static Task<Device?> FindOwnedAsync(
        MediaContext context,
        string deviceId,
        Guid ownerId
    ) =>
        context
            .Devices.AsNoTracking()
            .FirstOrDefaultAsync(row => row.DeviceId == deviceId && row.OwnerUserId == ownerId);

    public static Task<Device?> AvailableAsync(
        MediaContext context,
        string deviceId,
        Guid ownerId
    ) =>
        context
            .Devices.AsNoTracking()
            .Where(device => device.DeviceId == deviceId)
            .Where(device => device.OwnerUserId == null || device.OwnerUserId == ownerId)
            .FirstOrDefaultAsync();
}
