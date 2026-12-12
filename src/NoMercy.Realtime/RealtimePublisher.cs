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
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.Realtime.Resync;
using NoMercy.Realtime.Rooms;
using NoMercy.Rune.Engine;
using NoMercy.Rune.Realtime;

namespace NoMercy.Realtime;

internal sealed class RealtimePublisher(IHubContext<RealtimeHub> hub, VersionStore versions)
    : IRealtimePublisher
{
    private static readonly JsonSerializer Rune = RuneSerializer();

    private static JsonSerializer RuneSerializer()
    {
        JsonSerializer serializer = JsonSerializer.Create(RuneJson.Settings);
        serializer.Converters.Add(new JsonNodeConverter());
        return serializer;
    }

    public Task ToRoom(string room, string @event, object? payload) =>
        hub.Clients.Group(room).SendAsync(RealtimeHub.Message, Text(room, @event, payload));

    public Task ToConnection(string connectionId, string topic, string @event, object? payload) =>
        hub
            .Clients.Client(connectionId)
            .SendAsync(RealtimeHub.Message, Text(topic, @event, payload));

    public async Task<Envelope> ToRoomExcept(
        string room,
        string connectionId,
        string @event,
        object? payload
    )
    {
        Envelope stamped = Stamped(room, @event, payload);
        await hub
            .Clients.GroupExcept(room, [connectionId])
            .SendAsync(RealtimeHub.Message, RuneJson.Write(stamped));
        return stamped;
    }

    // The engine's own JSON text, not the hub's settings: every client reads it with the engine.
    private string Text(string topic, string @event, object? payload) =>
        RuneJson.Write(Stamped(topic, @event, payload));

    private Envelope Stamped(string topic, string @event, object? payload)
    {
        JToken? body = payload switch
        {
            null => null,
            _ => JToken.FromObject(payload, Rune),
        };
        return versions.Stamp(
            new()
            {
                Topic = topic,
                Event = @event,
                Payload = body,
            }
        );
    }

    public Task ToUser(Guid userId, string @event, object? payload) =>
        ToRoom(RoomNames.User(userId), @event, payload);

    public Task ToDevice(string deviceId, string @event, object? payload) =>
        ToRoom(RoomNames.Device(deviceId), @event, payload);

    public Task ToEveryone(string @event, object? payload) =>
        ToRoom(RoomNames.Server, @event, payload);
}
