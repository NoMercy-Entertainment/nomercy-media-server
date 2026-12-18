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

using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Devices;
using NoMercy.Networking.Http;
using NoMercy.Networking.Messaging;
using NoMercy.Pages.Dashboard.Actions;

namespace NoMercy.Api.WebSockets;

/// <summary>The device writes of the dashboard: the old devices routes and the devices page both run these.</summary>
public sealed class DeviceWrites(
    DeviceQueries deviceQueries,
    DeviceEdits deviceEdits,
    DeviceBusRegistry busRegistry,
    ConnectedClients connectedClients
) : IDeviceWrites
{
    public Task ClearLogs(CancellationToken ct) => deviceEdits.DeleteAllActivityLogsAsync();

    public async Task<int> RemoveOffline(CancellationToken ct)
    {
        List<Device> all = await deviceQueries.GetAllAsync();

        List<Device> offline =
        [
            .. all.Where(d =>
                !busRegistry.IsOnline(d.Id)
                && !connectedClients.Clients.Values.Any(c => c.Id == d.Id)
            ),
        ];

        foreach (Device device in offline)
        {
            busRegistry.ForceClose(device.Id);
            RemoveConnectedClientEntries(device.Id);
            await deviceEdits.DeleteDeviceWithLogsAsync(device.Id);
        }

        foreach (
            Guid ownerId in offline
                .Where(d => d.OwnerUserId is not null)
                .Select(d => d.OwnerUserId!.Value)
                .Distinct()
        )
            await busRegistry.BroadcastChange(ownerId);

        return offline.Count;
    }

    public async Task<bool> RemoveOne(Ulid deviceId, CancellationToken ct)
    {
        Device? device = await deviceQueries.GetByIdAsync(deviceId);
        if (device is null)
            return false;

        await deviceEdits.RevokeDeviceAsync(device, busRegistry.GetSessionId(device.Id));
        await busRegistry.ForceCloseRevokedAsync(device.Id);
        RemoveConnectedClientEntries(device.Id);

        await deviceEdits.DeleteDeviceWithLogsAsync(device.Id);

        if (device.OwnerUserId is not null)
            await busRegistry.BroadcastChange(device.OwnerUserId.Value);

        return true;
    }

    private void RemoveConnectedClientEntries(Ulid deviceId)
    {
        List<string> staleKeys =
        [
            .. connectedClients
                .Clients.Where(pair => pair.Value.Id == deviceId)
                .Select(pair => pair.Key),
        ];

        foreach (string key in staleKeys)
            connectedClients.Clients.TryRemove(key, out Client? _);
    }
}
