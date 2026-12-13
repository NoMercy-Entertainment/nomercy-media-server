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

using Microsoft.AspNetCore.SignalR;

namespace NoMercy.Realtime.Rooms;

/// <summary>Puts a connection in a room and takes it out, in the SignalR group and in the connection list, in one place.</summary>
public readonly record struct RoomMembership(IGroupManager Groups, RealtimeConnections Connections)
{
    public async Task Add(string connectionId, string room, CancellationToken ct = default)
    {
        await Groups.AddToGroupAsync(connectionId, room, ct);
        Connections.Joined(connectionId, room);
    }

    public async Task Remove(string connectionId, string room, CancellationToken ct = default)
    {
        await Groups.RemoveFromGroupAsync(connectionId, room, ct);
        Connections.Left(connectionId, room);
    }
}
