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
using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Users;
using NoMercy.Networking.Http;
using NoMercy.Networking.Messaging;
using NoMercy.Realtime;
using NoMercy.Realtime.Playback;
using NoMercy.Realtime.Rooms;

namespace NoMercy.Service.Realtime;

/// <summary>
/// The connection the playback commands address for a device: its old hub connection when it has one,
/// else its /realtime connection, which stands in the connected-client map until that connection closes.
/// </summary>
internal sealed class RealtimePlaybackDevices(
    ConnectedClients clients,
    IDbContextFactory<MediaContext> contexts,
    IHubContext<RealtimeHub> realtime
) : IRoomPresence
{
    public const string Endpoint = "/realtime";

    // Every member connection joins its user room on connect, so a close in this kind is the disconnect.
    public string Kind => RoomNames.UserKind;

    public async Task<string?> ConnectionFor(PlaybackCall call, string hub)
    {
        if (OldHubConnectionOf(call, hub) is { } old)
            return old;

        if (call.DeviceId is not { } deviceId)
            return null;

        return await Attach(call.OwnerId, deviceId, call.ConnectionId) switch
        {
            true => call.ConnectionId,
            false => null,
        };
    }

    public void Joined(string connectionId, string room) { }

    public void Left(string connectionId, string room) { }

    public void Closed(string connectionId)
    {
        if (clients.Clients.TryGetValue(connectionId, out Client? client) && IsRealtime(client))
            clients.Clients.TryRemove(connectionId, out Client? _);
    }

    private string? OldHubConnectionOf(PlaybackCall call, string hub) =>
        clients
            .ConnectionsFor(call.OwnerId, hub)
            .Where(connection => IsDevice(connection.Value.DeviceId, call.DeviceId))
            .Select(connection => connection.Key)
            .FirstOrDefault();

    private async Task<bool> Attach(Guid ownerId, string deviceId, string connectionId)
    {
        if (clients.Clients.TryGetValue(connectionId, out Client? attached))
            return IsRealtime(attached) && IsDevice(attached.DeviceId, deviceId);

        if (await StoredRowOf(ownerId, deviceId) is not { } row)
            return false;

        clients.Clients.TryAdd(connectionId, ClientOf(row, ownerId, connectionId));
        return true;
    }

    // A row another account owns is not this caller's device.
    private async Task<Device?> StoredRowOf(Guid ownerId, string deviceId)
    {
        await using MediaContext context = await contexts.CreateDbContextAsync();
        return await context
            .Devices.AsNoTracking()
            .Where(device => device.DeviceId == deviceId)
            .Where(device => device.OwnerUserId == null || device.OwnerUserId == ownerId)
            .FirstOrDefaultAsync();
    }

    private Client ClientOf(Device row, Guid ownerId, string connectionId) =>
        new()
        {
            Id = row.Id,
            Sub = ownerId,
            DeviceId = row.DeviceId,
            Name = row.Name,
            CustomName = row.CustomName,
            Type = row.Type,
            Os = row.Os,
            Browser = row.Browser,
            Model = row.Model,
            Version = row.Version,
            Ip = row.Ip,
            VolumePercent = row.VolumePercent,
            IsActive = true,
            Endpoint = Endpoint,
            Socket = realtime.Clients.Client(connectionId),
        };

    private static bool IsRealtime(Client client) => client.Endpoint == Endpoint;

    private static bool IsDevice(string connected, string? requested) =>
        string.Equals(connected, requested, StringComparison.OrdinalIgnoreCase);
}
