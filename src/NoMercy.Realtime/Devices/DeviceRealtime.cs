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
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Features;
using NoMercy.Realtime.Rooms;
using NoMercy.Realtime.Transfer;
using NoMercy.Rune;
using NoMercy.Rune.Engine;
using NoMercy.Rune.Realtime;

namespace NoMercy.Realtime.Devices;

/// <summary>The commands sent to a device room: the device's hello, and the transfer events.</summary>
public sealed class DeviceRealtime(DeviceRegistry devices, TransferCoordinator transfers)
    : IRealtimeFeature
{
    private const string TransferPrefix = "transfer.";
    private static readonly JsonSerializer Rune = JsonSerializer.Create(RuneJson.Settings);

    public string Kind => RoomNames.DeviceKind;

    public Task<RealtimeReply> Handle(
        RealtimeCaller caller,
        string connectionId,
        Envelope envelope,
        CancellationToken ct = default
    ) =>
        envelope.Event switch
        {
            DeviceEvents.Hello => Hello(caller, envelope),
            DeviceEvents.State => State(caller, envelope),
            _ when envelope.Event.StartsWith(TransferPrefix, StringComparison.Ordinal) =>
                transfers.Handle(caller, envelope),
            _ => Task.FromResult(
                RealtimeReply.Refused(
                    new Problem
                    {
                        Status = 404,
                        Title = "Unknown device event",
                        Detail = envelope.Event,
                    }
                )
            ),
        };

    private async Task<RealtimeReply> State(RealtimeCaller caller, Envelope envelope)
    {
        if (Read<DeviceState>(envelope.Payload) is not { } state)
            return RealtimeReply.Refused(
                new Problem { Status = 400, Title = "Invalid device state" }
            );

        if (caller.DeviceId != RoomNames.IdOf(envelope.Topic))
            return RealtimeReply.Refused(OnlyItself);

        await devices.State(caller, state);
        return RealtimeReply.Accepted();
    }

    private static Problem OnlyItself =>
        new() { Status = 403, Title = "A device describes only itself" };

    private async Task<RealtimeReply> Hello(RealtimeCaller caller, Envelope envelope)
    {
        DeviceHello? hello = Read<DeviceHello>(envelope.Payload);

        if (DeviceHelloRules.FirstInvalidField(hello) is { } field)
            return RealtimeReply.Refused(
                new Problem
                {
                    Status = 400,
                    Title = "Invalid device hello",
                    Detail = field,
                }
            );

        // A device describes only itself.
        if (caller.DeviceId != RoomNames.IdOf(envelope.Topic))
            return RealtimeReply.Refused(OnlyItself);

        await devices.Describe(caller, hello!);
        return RealtimeReply.Accepted();
    }

    private static T? Read<T>(JToken? payload)
        where T : class
    {
        try
        {
            return payload?.ToObject<T>(Rune);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
