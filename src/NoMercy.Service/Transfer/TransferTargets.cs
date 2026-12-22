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

using NoMercy.Api.WebSockets;
using NoMercy.Authorization;
using NoMercy.Database.Models.Users;
using NoMercy.Networking.Devices;
using NoMercy.Networking.Messaging;
using NoMercy.Service.Devices;

namespace NoMercy.Service.Transfer;

/// <summary>Finds the device a confirmed transfer moves a session to.</summary>
internal sealed class TransferTargets(
    ConnectedClients clients,
    DeviceBusRegistry bus,
    OwnedDevices owned,
    IUserCache users,
    ILogger<TransferTargets> logger
)
{
    /// <summary>The target among the user's devices on the hub, or its own row when it is only on /realtime.</summary>
    public async Task<TransferTarget?> Find(Guid ownerId, string deviceId, string hub)
    {
        (List<Device> devices, _) = await bus.WithOwnedTvsAsync(
            ownerId,
            clients.DevicesOn(ownerId, $"/{hub}")
        );
        Device? device = devices.Find(listed => DeviceIdentity.Same(listed.DeviceId, deviceId))
            ?? await owned.Find(ownerId, deviceId);

        if (users.GetUser(ownerId) is { } user && device is not null)
            return new(user, device, devices);

        logger.LogWarning(
            "Transfer to {DeviceId} confirmed, but its user or device is unknown: the session stays",
            deviceId
        );
        return null;
    }
}
