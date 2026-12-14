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

using NoMercy.Events;
using NoMercy.Events.Media;
using NoMercy.Networking.Dto;
using NoMercy.Realtime;

namespace NoMercy.Service.Realtime;

/// <summary>
/// Sends every notification on /realtime as "Notify" with the old hub's NotifyDto:
/// to the user's room when it names a user, to everyone when it does not.
/// </summary>
internal sealed class NotifyRealtime : EventSubscriber
{
    public const string Event = "Notify";

    private readonly IRealtimePublisher _realtime;

    public NotifyRealtime(IEventBus eventBus, IRealtimePublisher realtime)
    {
        _realtime = realtime;
        Track(eventBus.Subscribe<UserNotifiedEvent>(OnNotified));
    }

    private Task OnNotified(UserNotifiedEvent notified, CancellationToken ct)
    {
        NotifyDto payload = NotifyDto.Of(notified);

        return notified.UserId switch
        {
            { } userId => _realtime.ToUser(userId, Event, payload),
            null => _realtime.ToEveryone(Event, payload),
        };
    }
}
