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

using NoMercy.Api.Services.Cast;
using NoMercy.Api.WebSockets;
using NoMercy.NmSystem.Unions;
using NoMercy.Realtime.Devices;
using NoMercy.Setup.Cast;

namespace NoMercy.Service.Devices;

/// <summary>
/// The wake of /realtime, by client device id. It uses the two routes the old hub's wake uses:
/// the device bus when the device is on it, the server's own Cast wake when it is not.
/// </summary>
internal sealed class DeviceWake(OwnedDevices owned, DeviceBusRegistry bus, IServerCastWaker cast)
    : IDeviceWake
{
    public async Task<Found<DeviceWoken>> Wake(
        Guid ownerId,
        string deviceId,
        string kind,
        string? bearer
    )
    {
        if (!WakeKinds.Holds(kind))
            return new Refused("Unknown session kind");

        if (await owned.Find(ownerId, deviceId) is not { } device)
            return new NotFound();

        return DeviceWoken.Of(
            bus.IsOnline(device.Id) switch
            {
                true => await bus.SendAsync(device.Id, Frame(kind)),
                false => await cast.WakeAsync(device, ownerId, CastIntent.Idle(), bearer),
            }
        );
    }

    // The frame the device bus client knows: "wake_for_music" or "wake_for_video".
    private static WakeFrame Frame(string kind) =>
        new($"wake_for_{kind}", Guid.NewGuid().ToString());

    private sealed record WakeFrame(string type, string session_id);
}
