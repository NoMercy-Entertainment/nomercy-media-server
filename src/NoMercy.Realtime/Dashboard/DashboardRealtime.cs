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
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Features;
using NoMercy.Realtime.Rooms;
using NoMercy.Rune.Realtime;

namespace NoMercy.Realtime.Dashboard;

/// <summary>
/// The old dashboard hub's start and stop of the load monitor. They put this connection in the load
/// room and take it out; the room's watcher starts and stops the monitor, as a join and a leave do.
/// </summary>
public sealed class DashboardRealtime(IHubContext<RealtimeHub> hub, RealtimeConnections connections)
    : IRealtimeFeature
{
    public string Kind => RoomNames.Dashboard;

    public async Task<RealtimeReply> Handle(
        RealtimeCaller caller,
        string connectionId,
        Envelope envelope,
        CancellationToken ct = default
    )
    {
        RoomMembership membership = new(hub.Groups, connections);
        Task? change = (envelope.Topic, envelope.Event) switch
        {
            (RoomNames.DashboardResources, DashboardEvents.ResourcesStart) => membership.Add(
                connectionId,
                RoomNames.DashboardResources,
                ct
            ),
            (RoomNames.DashboardResources, DashboardEvents.ResourcesStop) => membership.Remove(
                connectionId,
                RoomNames.DashboardResources,
                ct
            ),
            _ => null,
        };

        if (change is null)
            return Refusal.Of(404, "Unknown dashboard request", envelope.Event);

        await change;

        return RealtimeReply.Accepted();
    }
}
