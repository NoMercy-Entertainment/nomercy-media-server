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
using Microsoft.Extensions.DependencyInjection;
using NoMercy.Api.WebSockets;
using NoMercy.Data.Repositories;
using NoMercy.Database;
using NoMercy.Database.Models.Users;
using NoMercy.Networking.Devices;
using NoMercy.NmSystem.Unions;
using NoMercy.Realtime.Devices;

namespace NoMercy.Service.Devices;

/// <summary>Forget and drop notices of /realtime, over the same device rows and repositories the old routes use.</summary>
internal sealed class DeviceLedger(
    IDbContextFactory<MediaContext> contexts,
    IServiceScopeFactory scopes,
    DeviceBusRegistry bus,
    IDeviceListChangeNotifier changes,
    IDeviceStateRepository state
) : IDeviceLedger
{
    public async Task<Found<ForgottenDevice>> Forget(Guid ownerId, string deviceId)
    {
        if (await Owned(ownerId, deviceId) is not { } device)
            return new NotFound();

        // The steps of the old forget route by row id, in its order: revoke, delete, close, tell.
        await using AsyncServiceScope scope = scopes.CreateAsyncScope();
        IDeviceRepository rows = scope.ServiceProvider.GetRequiredService<IDeviceRepository>();
        await rows.RevokeDeviceAsync(device, bus.GetSessionId(device.Id));
        await rows.DeleteDeviceAsync(device);
        await bus.ForceCloseRevokedAsync(device.Id);
        await changes.BroadcastChange(ownerId);

        return new ForgottenDevice(deviceId);
    }

    public async Task<IReadOnlyList<DeviceNotice>> TakeNotices(Guid ownerId) =>
        [
            .. (await state.TakePendingDropNoticesAsync(ownerId)).Select(notice => new DeviceNotice(
                notice.DeviceName,
                notice.Reason
            )),
        ];

    // Another user's device is not found: the caller learns nothing about its id.
    private async Task<Device?> Owned(Guid ownerId, string deviceId)
    {
        await using MediaContext context = await contexts.CreateDbContextAsync();

        return await context
            .Devices.AsNoTracking()
            .FirstOrDefaultAsync(row => row.DeviceId == deviceId && row.OwnerUserId == ownerId);
    }
}
