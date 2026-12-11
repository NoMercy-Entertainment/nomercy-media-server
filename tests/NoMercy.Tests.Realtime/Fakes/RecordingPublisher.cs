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

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.Realtime;
using NoMercy.Realtime.Rooms;
using NoMercy.Rune.Engine;
using NoMercy.Rune.Realtime;

namespace NoMercy.Tests.Realtime.Fakes;

/// <summary>Keeps every message in send order, with the payload as the wire JSON a client reads.</summary>
internal sealed class RecordingPublisher : IRealtimePublisher
{
    internal sealed record Sent(string Room, string Event, JToken? Payload);

    private static readonly JsonSerializer Rune = JsonSerializer.Create(RuneJson.Settings);

    public List<Sent> Messages { get; } = [];

    public IEnumerable<Sent> Of(string @event) =>
        Messages.Where(message => message.Event == @event);

    public Task ToRoom(string room, string @event, object? payload)
    {
        Messages.Add(
            new(
                room,
                @event,
                payload switch
                {
                    null => null,
                    _ => JToken.FromObject(payload, Rune),
                }
            )
        );
        return Task.CompletedTask;
    }

    public async Task<Envelope> ToRoomExcept(
        string room,
        string connectionId,
        string @event,
        object? payload
    )
    {
        await ToRoom(room, @event, payload);
        return new()
        {
            Topic = room,
            Event = @event,
            Payload = Messages[^1].Payload,
            Version = Messages.Count,
        };
    }

    public Task ToUser(Guid userId, string @event, object? payload) =>
        ToRoom(RoomNames.User(userId), @event, payload);

    public Task ToDevice(string deviceId, string @event, object? payload) =>
        ToRoom(RoomNames.Device(deviceId), @event, payload);

    public Task ToEveryone(string @event, object? payload) =>
        ToRoom(RoomNames.Server, @event, payload);

    public Task ToConnection(string connectionId, string topic, string @event, object? payload) =>
        ToRoom($"connection:{connectionId}", @event, payload);
}
