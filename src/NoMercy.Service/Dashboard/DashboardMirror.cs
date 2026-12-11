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

namespace NoMercy.Service.Dashboard;

/// <summary>
/// Sends every message of the old dashboard hub a second time, on /realtime, under the same event name.
/// The old send runs first and is not changed; every other hub passes through.
/// </summary>
internal sealed class DashboardMirror(IClientMessenger old, IRealtimePublisher realtime)
    : IClientMessenger
{
    private const string DashboardHub = "dashboardHub";

    public const string ResourceUpdate = "ResourceUpdate";
    public const string NewLog = "NewLog";

    public async Task SendToAll(string name, string endpoint, object? data = null)
    {
        await old.SendToAll(name, endpoint, data);

        if (endpoint == DashboardHub)
            await realtime.ToEveryone(name, data);
    }

    public async Task SendToModerators(string name, string endpoint, object? data = null)
    {
        await old.SendToModerators(name, endpoint, data);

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

    public Task SendTo(string name, string endpoint, Guid userId, object? data = null) =>
        old.SendTo(name, endpoint, userId, data);

    public Task<int> SendToDevice(
        string name,
        string endpoint,
        Guid userId,
        string deviceId,
        object? data = null
    ) => old.SendToDevice(name, endpoint, userId, deviceId, data);

    public Task SendToOthers(
        string name,
        string endpoint,
        Guid userId,
        string excludedConnectionId,
        object? data = null
    ) => old.SendToOthers(name, endpoint, userId, excludedConnectionId, data);
}
