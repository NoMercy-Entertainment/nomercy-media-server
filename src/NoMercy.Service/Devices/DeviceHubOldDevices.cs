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
using NoMercy.Api.Hubs;
using NoMercy.Networking.Messaging;
using NoMercy.Realtime.Devices;
using NoMercy.Rune.Engine;

namespace NoMercy.Service.Devices;

/// <summary>Sends a /realtime device command over the old device hub, to that device's connections only.</summary>
internal sealed class DeviceHubOldDevices(IHubContext<DeviceHub> hub, ConnectedClients clients)
    : IOldDeviceHub
{
    private const string Endpoint = "/deviceHub";

    public Task Send(string deviceId, string @event, object payload)
    {
        List<string> connections =
        [
            .. clients
                .Clients.Where(entry =>
                    entry.Value.DeviceId == deviceId && entry.Value.Endpoint == Endpoint
                )
                .Select(entry => entry.Key),
        ];

        // The engine's own JSON text, as RuneChange goes over this hub.
        return connections.Count switch
        {
            0 => Task.CompletedTask,
            _ => hub.Clients.Clients(connections).SendAsync(@event, RuneJson.Write(payload)),
        };
    }
}
