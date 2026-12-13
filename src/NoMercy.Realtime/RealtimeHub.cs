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

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Devices;
using NoMercy.Realtime.Features;
using NoMercy.Realtime.Resync;
using NoMercy.Realtime.Rooms;
using NoMercy.Rune;
using NoMercy.Rune.Engine;
using NoMercy.Rune.Realtime;

namespace NoMercy.Realtime;

/// <summary>
/// The one realtime endpoint. It only joins and leaves rooms, answers a resync and routes a command to its feature.
/// Every argument and answer is the engine's JSON text.
/// </summary>
[Authorize(Policy = RealtimePolicies.GuestOrMember)]
public sealed class RealtimeHub(
    IRealtimeCallers callers,
    RoomRights rights,
    VersionStore versions,
    RealtimeConnections connections,
    DeviceRegistry devices,
    IEnumerable<IRealtimeFeature> features,
    ILogger<RealtimeHub>? logger = null
) : Hub
{
    public const string Message = "Message";

    private readonly Dictionary<string, IRealtimeFeature> _features = features.ToDictionary(
        feature => feature.Kind
    );

    public override async Task OnConnectedAsync()
    {
        RealtimeCaller? caller = callers.Of(Context);

        if (caller is null)
        {
            Context.Abort();
            return;
        }

        connections.Open(Context, caller);

        if (caller.UserId is { } userId)
            await Add(RoomNames.User(userId));
        if (caller.DeviceId is { } deviceId)
            await Add(RoomNames.Device(deviceId));
        if (rights.CanJoin(caller, RoomNames.Server))
            await Add(RoomNames.Server);

        await devices.Connected(caller);
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        connections.Close(Context.ConnectionId);

        if (callers.Of(Context) is { } caller)
            await devices.Disconnected(caller);

        await base.OnDisconnectedAsync(exception);
    }

    public async Task<string> Join(string roomsText)
    {
        RealtimeCaller? caller = Caller();
        List<string> refused = [];

        foreach (string room in Read<string[]>(roomsText) ?? [])
        {
            if (caller is not null && rights.CanJoin(caller, room))
                await Add(room);
            else
                refused.Add(room);
        }

        RealtimeReply reply = refused.Count switch
        {
            0 => RealtimeReply.Accepted(),
            _ => RealtimeReply.Refused(
                new()
                {
                    Status = 403,
                    Title = "Not allowed in these rooms",
                    Detail = string.Join(", ", refused),
                }
            ),
        };

        return RuneJson.Write(reply);
    }

    public async Task Leave(string roomsText)
    {
        foreach (string room in Read<string[]>(roomsText) ?? [])
        {
            await Groups.RemoveFromGroupAsync(Context.ConnectionId, room);
            connections.Left(Context.ConnectionId, room);
        }
    }

    /// <summary>The missed messages per room, from the last version the client saw; only rooms it may read.</summary>
    public Task<string> Resync(string seenText)
    {
        RealtimeCaller? caller = Caller();
        Dictionary<string, long> seen = Read<Dictionary<string, long>>(seenText) ?? [];

        List<RoomResync> missed = caller switch
        {
            null => [],
            _ => seen.Where(pair => rights.CanJoin(caller, pair.Key))
                .Select(pair => Missed(caller, pair.Key, pair.Value))
                .ToList(),
        };

        return Task.FromResult(RuneJson.Write(missed));
    }

    // A room whose history is too short reloads; its feature adds what it still keeps of the missed part.
    private RoomResync Missed(RealtimeCaller caller, string room, long seen)
    {
        RoomResync resync = versions.Since(room, seen);

        if (
            !resync.Reload
            || !_features.TryGetValue(RoomNames.KindOf(room), out IRealtimeFeature? feature)
        )
            return resync;

        return resync with
        {
            Envelopes = feature.CatchUp(caller, room, seen),
        };
    }

    public async Task<string> Send(string envelopeText)
    {
        RealtimeCaller? caller = Caller();
        Envelope? envelope = Read<Envelope>(envelopeText);

        if (caller is null || envelope is null || !CanSend(caller, envelope.Topic))
            return RuneJson.Write(
                RealtimeReply.Refused(new() { Status = 403, Title = "Not allowed in this room" })
            );

        if (RequestRights.RefusalFor(caller, envelope, logger) is { } refusal)
            return RuneJson.Write(refusal);

        if (!_features.TryGetValue(RoomNames.KindOf(envelope.Topic), out IRealtimeFeature? feature))
            return RuneJson.Write(
                RealtimeReply.Refused(new() { Status = 404, Title = "No feature for this room" })
            );

        return RuneJson.Write(
            await feature.Handle(caller, Context.ConnectionId, envelope, Context.ConnectionAborted)
        );
    }

    // A picker may command another device of its own account (a transfer); joining that device's room stays refused.
    private bool CanSend(RealtimeCaller caller, string room) =>
        rights.CanJoin(caller, room)
        || (
            RoomNames.KindOf(room) == RoomNames.DeviceKind
            && devices.Owns(caller, RoomNames.IdOf(room))
        );

    // A revoked guest keeps no right, even on a connection that is still open.
    private RealtimeCaller? Caller()
    {
        RealtimeCaller? caller = callers.Of(Context);
        return caller switch
        {
            null => null,
            _ when connections.IsRevoked(caller) => null,
            _ => caller,
        };
    }

    private async Task Add(string room)
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, room);
        connections.Joined(Context.ConnectionId, room);
    }

    private static T? Read<T>(string text)
    {
        try
        {
            return JsonConvert.DeserializeObject<T>(text, RuneJson.Settings);
        }
        catch (JsonException)
        {
            return default;
        }
    }
}
