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
using NoMercy.Service.Realtime;

namespace NoMercy.Service.Dashboard;

/// <summary>
/// Sends every message of the old dashboard hub a second time, on /realtime, under the same event name.
/// The old send runs first and is not changed; every other hub passes through.
/// </summary>
internal sealed class DashboardMirror(IClientMessenger old, IRealtimePublisher realtime)
    : MessengerDecorator(old)
{
    private const string DashboardHub = "dashboardHub";

    public const string ResourceUpdate = "ResourceUpdate";
    public const string NewLog = "NewLog";

    public override async Task SendToAll(string name, string endpoint, object? data = null)
    {
        await Old.SendToAll(name, endpoint, data);

        if (endpoint == DashboardHub)
            await realtime.ToEveryone(name, data);
    }

    public override async Task SendToModerators(string name, string endpoint, object? data = null)
    {
        await Old.SendToModerators(name, endpoint, data);

        if (endpoint == DashboardHub)
            await realtime.ToRoom(RoomOf(name), name, data);
    }

    // The two streams have their own room, so a client pays for them only while it shows them.
    private static string RoomOf(string name) =>
        name switch
        {
            ResourceUpdate => RoomNames.DashboardResources,
            NewLog => RoomNames.DashboardLogs,
            _ => RoomNames.Dashboard,
        };
}
