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

using System.Threading.Channels;
using NoMercy.NmSystem.SystemCalls;
using NoMercy.Notifications.Transports;

namespace NoMercy.Notifications.Push;

/// <summary>
/// Keeps push off the event-publishing path. IEventBus.PublishAsync awaits its
/// subscribers one after another, so a dispatcher that talks to nomercy.tv
/// inline makes every publisher wait on a relay round trip — and a server that
/// cannot currently reach nomercy.tv would stall on the timeout, once per
/// event, while encoding and streaming wait behind it.
///
/// Bounded and dropping: a self-hosted server that has been offline for an hour
/// must not wake up to an hour of stale notifications, and it must not have
/// spent that hour growing a queue in memory.
/// </summary>
public class PushDispatchQueue(
    IPushDispatcher dispatcher,
    NotificationDispatcher notificationDispatcher,
    PushHealth? health = null
) : IPushDispatchQueue
{
    private const int Capacity = 256;

    private readonly Channel<PushDispatchRequest> _queue =
        Channel.CreateBounded<PushDispatchRequest>(
            new BoundedChannelOptions(Capacity)
            {
                FullMode = BoundedChannelFullMode.Wait,
                SingleReader = true,
            }
        );

    private int _dropped;

    // TryWrite never waits: on a full queue it answers false and the message is dropped.
    public void Enqueue(PushDispatchRequest request)
    {
        if (!_queue.Writer.TryWrite(request))
            Interlocked.Increment(ref _dropped);
    }

    // Once per burst, when the queue is empty again.
    private async Task ReportDroppedAsync()
    {
        if (health is null || _queue.Reader.Count > 0)
            return;

        int dropped = Interlocked.Exchange(ref _dropped, 0);
        if (dropped > 0)
            await health.DroppedAsync(dropped);
    }

    public async Task DrainAsync(CancellationToken cancellationToken)
    {
        await foreach (PushDispatchRequest request in _queue.Reader.ReadAllAsync(cancellationToken))
        {
            try
            {
                await DeliverAsync(request, cancellationToken);
            }
            // An HttpClient timeout surfaces as a TaskCanceledException, which
            // is an OperationCanceledException. Letting it out would end the
            // drain loop for the lifetime of the process over one slow relay.
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                Logger.Notify($"Push dispatch to channel {request.Channel} timed out");
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                Logger.Notify(
                    $"Push dispatch to channel {request.Channel} failed: {exception.Message}"
                );
            }

            await ReportDroppedAsync();
        }
    }

    private Task DeliverAsync(PushDispatchRequest request, CancellationToken cancellationToken)
    {
        if (request.UserId is { } userId)
        {
            return notificationDispatcher.DispatchAsync(
                new(userId, request.Hub ?? string.Empty, request.Channel, request.Payload),
                cancellationToken
            );
        }

        return dispatcher.DispatchAsync(
            request.Channel,
            request.Payload,
            request.AccessToken,
            request.Audience,
            cancellationToken
        );
    }
}
