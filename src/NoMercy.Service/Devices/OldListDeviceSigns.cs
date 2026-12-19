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
using NoMercy.Data.Repositories;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Devices;
using NoMercy.Networking.Devices;
using NoMercy.Networking.Discovery;
using NoMercy.Realtime.Devices;

namespace NoMercy.Service.Devices;

/// <summary>The signs of the old device list, from the one composer the old hub and the old bus use.</summary>
internal sealed class OldListDeviceSigns(
    DeviceQueries rows,
    DeviceBusRegistry bus,
    ICastMdnsRegistry cast
) : IDeviceSigns
{
    // Google Cast listens on this port on every Cast device.
    private const int CastPort = 8009;

    public async Task<IReadOnlyList<DeviceSign>> Of(Guid ownerId)
    {
        List<Device> listed = await rows.GetListedDevicesAsync(ownerId);
        Dictionary<Ulid, string> clientIds = listed.ToDictionary(
            row => row.Id,
            row => row.DeviceId
        );

        return DeviceListComposer
            .Compose(listed, bus.IsOnline, bus.GetStatus, cast, bus.IsOnMusicHub)
            .Select(item => Sign(item, clientIds.GetValueOrDefault(item.DeviceId)))
            .ToList();
    }

    // A Cast device that never ran the app has no client id: its fingerprint ("cast:" + Google's id) stands in.
    private static DeviceSign Sign(DeviceListItem item, string? clientId) =>
        new(clientId ?? item.Fingerprint, item.Fingerprint)
        {
            Foreground = item.Foreground,
            ScreenOn = item.ScreenOn,
            CastReachable = item.CastReachable,
            IsRegisteredClient = item.IsRegisteredClient,
            Name = item.Name,
            Lan = item.LanIp switch
            {
                { Length: > 0 } ip => new() { Ip = ip, Port = CastPort },
                _ => null,
            },
            LastSeen = item.LastSeenAt switch
            {
                { } seen => new DateTimeOffset(DateTime.SpecifyKind(seen, DateTimeKind.Utc)),
                _ => null,
            },
        };
}
