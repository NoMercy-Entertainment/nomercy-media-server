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

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using Newtonsoft.Json.Linq;
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Devices;
using NoMercy.Realtime.Rooms;
using NoMercy.Rune;
using NoMercy.Rune.Realtime;

namespace NoMercy.Realtime.Transfer;

/// <summary>
/// Moves a session from one device to another (device contract, section 4): start on the target,
/// and only after the target's ack stop the source. A fail or no ack in time leaves the source playing.
/// </summary>
public sealed class TransferCoordinator(
    DeviceRegistry devices,
    TransferHandlers handlers,
    IRealtimePublisher publisher,
    IOldDeviceHub oldHub,
    RealtimeOptions options,
    TimeProvider time
)
{
    private sealed record Pending(
        string TransferId,
        Guid OwnerId,
        string Source,
        string Target,
        string? Requester,
        ITransferHandler Handler,
        TransferSnapshot Snapshot,
        ITimer Timer
    );

    private sealed record TransferAsk(string TransferId, string Source, string Target);

    private sealed record PlayingSession(ITransferHandler Handler, TransferSnapshot Snapshot);

    private readonly ConcurrentDictionary<string, Pending> _pending = new();
    private readonly ConcurrentDictionary<string, long> _versions = new();

    public Task<RealtimeReply> Handle(RealtimeCaller caller, Envelope envelope)
    {
        string deviceId = RoomNames.IdOf(envelope.Topic);
        JObject payload = envelope.Payload as JObject ?? new JObject();

        return envelope.Event switch
        {
            TransferEvents.Request => Request(caller, deviceId, payload),
            TransferEvents.Ack => Ack(deviceId, payload),
            TransferEvents.Fail => Fail(deviceId, payload),
            TransferEvents.Stopped => Task.FromResult(RealtimeReply.Accepted()),
            _ => Task.FromResult(Refused(404, "Unknown transfer event", envelope.Event)),
        };
    }

    private async Task<RealtimeReply> Request(RealtimeCaller caller, string source, JObject payload)
    {
        if (!TryReadAsk(payload, source, out TransferAsk? ask, out RealtimeReply? invalid))
            return invalid;

        // The session belongs to the account of the source device: only that account may move it.
        DeviceRegistry.KnownDevice? from = devices.Find(source);
        if (from is null || !devices.Owns(caller, source))
            return Refused(403, "No right on this session");

        DeviceRegistry.KnownDevice? to = await devices.Load(ask.Target);
        if (to is null || to.OwnerId != from.OwnerId)
            return Refused(404, "Unknown target device", ask.Target);

        if (await FindPlaying(from.OwnerId, source) is not { } playing)
            return Refused(404, "Nothing plays on the source device", source);

        if (!to.Kinds.Contains(playing.Handler.Kind))
            return Refused(409, "The target cannot run this session", playing.Handler.Kind);

        return await Begin(ask, from.OwnerId, caller.DeviceId, playing);
    }

    private static bool TryReadAsk(
        JObject payload,
        string source,
        [NotNullWhen(true)] out TransferAsk? ask,
        [NotNullWhen(false)] out RealtimeReply? refusal
    )
    {
        ask = null;

        if (Text(payload, "transferId") is not { } transferId)
        {
            refusal = Invalid("transferId");
            return false;
        }

        if (Text(payload, "targetDeviceId") is not { } target)
        {
            refusal = Invalid("targetDeviceId");
            return false;
        }

        if (Text(payload, "sourceDeviceId") is { } named && named != source)
        {
            refusal = Invalid("sourceDeviceId");
            return false;
        }

        ask = new(transferId, source, target);
        refusal = null;
        return true;
    }

    private async Task<RealtimeReply> Begin(
        TransferAsk ask,
        Guid ownerId,
        string? requester,
        PlayingSession playing
    )
    {
        ITimer timer = time.CreateTimer(
            state => _ = TimedOut(ask.TransferId),
            null,
            options.Transfer.AckTimeout,
            Timeout.InfiniteTimeSpan
        );
        Pending pending = new(
            ask.TransferId,
            ownerId,
            ask.Source,
            ask.Target,
            requester,
            playing.Handler,
            playing.Snapshot,
            timer
        );
        if (!_pending.TryAdd(ask.TransferId, pending))
        {
            await timer.DisposeAsync();
            return Refused(409, "This transfer is already running", ask.TransferId);
        }

        await ToDevice(
            ask.Target,
            TransferEvents.Start,
            new TransferStart(ask.TransferId, NextTransferSession(playing))
        );

        return RealtimeReply.Accepted();
    }

    private TransferSession NextTransferSession(PlayingSession playing)
    {
        long version = _versions.AddOrUpdate(playing.Snapshot.SessionId, 1, (_, last) => last + 1);
        return new(
            playing.Snapshot.SessionId,
            playing.Handler.Kind,
            playing.Snapshot.State,
            version
        );
    }

    private async Task<RealtimeReply> Ack(string deviceId, JObject payload)
    {
        if (!TryTake(payload, deviceId, out Pending? transfer, out RealtimeReply? refusal))
            return refusal;

        await transfer.Handler.Stop(transfer.OwnerId, transfer.Source);
        await transfer.Handler.Start(transfer.OwnerId, transfer.Target, transfer.Snapshot);

        string sessionId = transfer.Snapshot.SessionId;
        await ToDevice(
            transfer.Source,
            TransferEvents.Stop,
            new TransferStop(transfer.TransferId, sessionId)
        );
        await publisher.ToUser(
            transfer.OwnerId,
            TransferEvents.Done,
            new TransferDone(transfer.TransferId, sessionId, transfer.Source, transfer.Target)
        );

        return RealtimeReply.Accepted();
    }

    private async Task<RealtimeReply> Fail(string deviceId, JObject payload)
    {
        if (!TryTake(payload, deviceId, out Pending? transfer, out RealtimeReply? refusal))
            return refusal;

        await Failed(transfer, Text(payload, "reason") ?? "start_failed");
        return RealtimeReply.Accepted();
    }

    private async Task TimedOut(string transferId)
    {
        if (_pending.TryRemove(transferId, out Pending? transfer))
        {
            await transfer.Timer.DisposeAsync();
            await Failed(transfer, TransferEvents.AckTimeoutReason);
        }
    }

    // The source keeps playing; it and the picker that asked hear why.
    private async Task Failed(Pending transfer, string reason)
    {
        TransferFailed failed = new(transfer.TransferId, reason);
        await publisher.ToDevice(transfer.Source, TransferEvents.Failed, failed);

        if (transfer.Requester is { } requester && requester != transfer.Source)
            await publisher.ToDevice(requester, TransferEvents.Failed, failed);
    }

    // Until every client listens on /realtime, an old client hears the command on the old device hub too.
    private async Task ToDevice(string deviceId, string @event, object payload)
    {
        await publisher.ToDevice(deviceId, @event, payload);

        if (await devices.Load(deviceId) is { IsOldClient: true })
            await oldHub.Send(deviceId, @event, payload);
    }

    // Only the target answers for its transfer, and only once: the ack, the fail or the timeout, whichever comes first.
    private bool TryTake(
        JObject payload,
        string deviceId,
        [NotNullWhen(true)] out Pending? transfer,
        [NotNullWhen(false)] out RealtimeReply? refusal
    )
    {
        string? transferId = Text(payload, "transferId");
        transfer = null;

        if (transferId is null || !_pending.TryGetValue(transferId, out Pending? found))
        {
            refusal = Refused(404, "No running transfer", transferId);
            return false;
        }

        if (found.Target != deviceId)
        {
            refusal = Refused(403, "Only the target answers a transfer");
            return false;
        }

        if (!_pending.TryRemove(transferId, out _))
        {
            refusal = Refused(404, "No running transfer", transferId);
            return false;
        }

        found.Timer.Dispose();
        transfer = found;
        refusal = null;
        return true;
    }

    private async Task<PlayingSession?> FindPlaying(Guid ownerId, string deviceId)
    {
        foreach (ITransferHandler handler in handlers.All)
            if (await handler.Read(ownerId, deviceId) is { } snapshot)
                return new(handler, snapshot);

        return null;
    }

    private static RealtimeReply Invalid(string field) =>
        Refused(400, "Invalid transfer request", field);

    private static string? Text(JObject payload, string field) =>
        true switch
        {
            _ when payload[field] is JValue { Type: JTokenType.String } value
                    && value.Value<string>() is { Length: > 0 } text => text,
            _ => null,
        };

    private static RealtimeReply Refused(int status, string title, string? detail = null) =>
        RealtimeReply.Refused(
            new Problem
            {
                Status = status,
                Title = title,
                Detail = detail,
            }
        );
}
