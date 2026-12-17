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

using NoMercy.Networking.Messaging;
using NoMercy.Realtime;
using NoMercy.Realtime.Rooms;

namespace NoMercy.Service.Realtime;

/// <summary>
/// Sends every message of the old ripper and drives hubs a second time, to its room on /realtime.
/// The old send runs first and is not changed; every other hub passes through.
/// </summary>
internal sealed class DriveMirror(IClientMessenger old, IRealtimePublisher realtime)
    : MessengerDecorator(old)
{
    public override async Task SendToAll(string name, string endpoint, object? data = null)
    {
        await Old.SendToAll(name, endpoint, data);

        if (RoomOf(endpoint) is { } room)
            await realtime.ToRoom(room, name, data);
    }

    private static string? RoomOf(string endpoint) =>
        endpoint switch
        {
            "ripperHub" => RoomNames.Ripper,
            "drivesHub" => RoomNames.Drives,
            _ => null,
        };
}
