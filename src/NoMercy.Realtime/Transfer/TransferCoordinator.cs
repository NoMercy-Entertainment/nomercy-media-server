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
        string? transferId = Text(payload, "transferId");
        string? target = Text(payload, "targetDeviceId");

        if (transferId is null)
            return Refused(400, "Invalid transfer request", "transferId");
        if (target is null)
            return Refused(400, "Invalid transfer request", "targetDeviceId");
        if (Text(payload, "sourceDeviceId") is { } named && named != source)
            return Refused(400, "Invalid transfer request", "sourceDeviceId");

        // The session belongs to the account of the source device: only that account may move it.
        DeviceRegistry.KnownDevice? from = devices.Find(source);
        if (from is null || !devices.Owns(caller, source))
            return Refused(403, "No right on this session");

        DeviceRegistry.KnownDevice? to = await devices.Load(target);
        if (to is null || to.OwnerId != from.OwnerId)
            return Refused(404, "Unknown target device", target);

        (ITransferHandler handler, TransferSnapshot snapshot)? session = await ActiveSession(
            from.OwnerId,
            source
        );
        if (session is not { } active)
            return Refused(404, "Nothing plays on the source device", source);

        if (!to.Kinds.Contains(active.handler.Kind))
            return Refused(409, "The target cannot run this session", active.handler.Kind);

        ITimer timer = time.CreateTimer(
            state => _ = TimedOut(transferId),
            null,
            options.Transfer.AckTimeout,
            Timeout.InfiniteTimeSpan
        );
        if (
            !_pending.TryAdd(
                transferId,
                new(
                    transferId,
                    from.OwnerId,
                    source,
                    target,
                    caller.DeviceId,
                    active.handler,
                    active.snapshot,
                    timer
                )
            )
        )
        {
            await timer.DisposeAsync();
            return Refused(409, "This transfer is already running", transferId);
        }

        long version = _versions.AddOrUpdate(active.snapshot.SessionId, 1, (_, last) => last + 1);
        TransferSession sent = new(
            active.snapshot.SessionId,
            active.handler.Kind,
            active.snapshot.State,
            version
        );
        await ToDevice(target, TransferEvents.Start, new TransferStart(transferId, sent));

        return RealtimeReply.Accepted();
    }

    private async Task<RealtimeReply> Ack(string deviceId, JObject payload)
    {
        Taken taken = Take(Text(payload, "transferId"), deviceId);
        if (taken.Transfer is not { } transfer)
            return taken.Refusal!;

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
        Taken taken = Take(Text(payload, "transferId"), deviceId);
        if (taken.Transfer is not { } transfer)
            return taken.Refusal!;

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

    private readonly record struct Taken(Pending? Transfer, RealtimeReply? Refusal);

    // Only the target answers for its transfer, and only once: the ack, the fail or the timeout, whichever comes first.
    private Taken Take(string? transferId, string deviceId)
    {
        if (transferId is null || !_pending.TryGetValue(transferId, out Pending? transfer))
            return new(null, Refused(404, "No running transfer", transferId));
        if (transfer.Target != deviceId)
            return new(null, Refused(403, "Only the target answers a transfer"));
        if (!_pending.TryRemove(transferId, out _))
            return new(null, Refused(404, "No running transfer", transferId));

        transfer.Timer.Dispose();
        return new(transfer, null);
    }

    private async Task<(ITransferHandler handler, TransferSnapshot snapshot)?> ActiveSession(
        Guid ownerId,
        string deviceId
    )
    {
        foreach (ITransferHandler handler in handlers.All)
            if (await handler.Read(ownerId, deviceId) is { } snapshot)
                return (handler, snapshot);

        return null;
    }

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
