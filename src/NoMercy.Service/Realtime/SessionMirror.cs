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
/// Sends the messages of the old music and video hubs a second time on /realtime, under the same event name.
/// The old send runs first and is not changed. A user-wide send goes to the user's session room; a send to
/// one device goes to that device's room; a send to the others goes to every other device room of the user;
/// a send to every connection goes to everyone on /realtime.
/// </summary>
/// <param name="realtimeDevices">The ids of a user's devices with an open /realtime connection.</param>
internal sealed class SessionMirror(
    IClientMessenger old,
    IRealtimePublisher realtime,
    ConnectedClients oldConnections,
    Func<Guid, IReadOnlyList<string>> realtimeDevices
) : MessengerDecorator(old)
{
    private const string MusicHub = "musicHub";
    private const string VideoHub = "videoHub";

    // A send to every connection of the hub (a library refresh) goes to every member connection of /realtime.
    // A notification already reaches /realtime through NotifyRealtime, so it is not sent a second time.
    public override async Task SendToAll(string name, string endpoint, object? data = null)
    {
        await Old.SendToAll(name, endpoint, data);

        if (IsMirrored(endpoint) && name != NotifyRealtime.Event)
            await realtime.ToEveryone(name, data);
    }

    public override async Task SendTo(
        string name,
        string endpoint,
        Guid userId,
        object? data = null
    )
    {
        await Old.SendTo(name, endpoint, userId, data);

        if (SessionRoom(endpoint, userId) is { } room)
            await realtime.ToRoom(room, name, data);
    }

    public override async Task<int> SendToDevice(
        string name,
        string endpoint,
        Guid userId,
        string deviceId,
        object? data = null
    )
    {
        int delivered = await Old.SendToDevice(name, endpoint, userId, deviceId, data);

        if (IsMirrored(endpoint))
            await realtime.ToDevice(deviceId, name, data);

        return delivered;
    }

    public override async Task SendToOthers(
        string name,
        string endpoint,
        Guid userId,
        string excludedConnectionId,
        object? data = null
    )
    {
        await Old.SendToOthers(name, endpoint, userId, excludedConnectionId, data);

        if (!IsMirrored(endpoint))
            return;

        string? sender = SenderDevice(excludedConnectionId);
        await Task.WhenAll(
            realtimeDevices(userId)
                .Where(deviceId =>
                    !string.Equals(deviceId, sender, StringComparison.OrdinalIgnoreCase)
                )
                .Select(deviceId => realtime.ToDevice(deviceId, name, data))
        );
    }

    // The device that holds the excluded old connection; null once that connection is gone.
    private string? SenderDevice(string connectionId) =>
        oldConnections.Clients.GetValueOrDefault(connectionId)?.DeviceId;

    private static bool IsMirrored(string endpoint) => endpoint is MusicHub or VideoHub;

    private static string? SessionRoom(string endpoint, Guid userId) =>
        endpoint switch
        {
            MusicHub => RoomNames.MusicSession(userId.ToString()),
            VideoHub => RoomNames.VideoSession(userId.ToString()),
            _ => null,
        };
}
