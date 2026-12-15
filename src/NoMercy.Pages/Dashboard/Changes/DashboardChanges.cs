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

using NoMercy.Database.Models.Encoder;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Queue;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Models.TvShows;
using NoMercy.Encoder.LiveTranscode;
using NoMercy.Events;
using NoMercy.Events.Encoding;
using NoMercy.Events.Inbox;
using NoMercy.Events.Media;
using NoMercy.Events.Playback;
using NoMercy.Events.Plugins;
using NoMercy.Events.Users;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.Rune;
using DeviceData = NoMercy.Database.Models.Users.Device;

namespace NoMercy.Pages.Dashboard.Changes;

/// <summary>
/// An event that changes a dashboard table tells every client, so the table loads again without a page reload.
/// The change names no row: the slot checks the right of whoever asks.
/// </summary>
public sealed class DashboardChanges : EventSubscriber
{
    private readonly IChangePublisher _publisher;

    public DashboardChanges(IEventBus eventBus, IChangePublisher publisher)
    {
        _publisher = publisher;

        Tell<EncodingCompletedEvent>(eventBus, Change.Of<EncodingHistory>());
        Tell<EncodingFailedEvent>(eventBus, Change.Of<EncodingHistory>());
        Tell<EncodingFailedEvent>(eventBus, Change.Of<IncompleteEncode>());
        Tell<EncodingCompletedEvent>(eventBus, Change.Of<IncompleteEncode>());
        Tell<UserPermissionsChangedEvent>(eventBus, Change.Of<User>());
        Tell<InboxItemDetectedEvent>(eventBus, Change.Of<InboxItem>());
        Tell<InboxItemUpdatedEvent>(eventBus, Change.Of<InboxItem>());
        Tell<PluginLoadedEvent>(eventBus, Change.Of<PluginInfo>());
        Tell<PluginDisabledEvent>(eventBus, Change.Of<PluginInfo>());
        Tell<DeviceChangedEvent>(eventBus, Change.Of<DeviceData>());
        Tell<SpecialChangedEvent>(eventBus, Change.Of<Special>());
        Tell<LiveSessionChangedEvent>(eventBus, Change.Of<LiveSessionSnapshot>());
        Tell<EncodingQueuedEvent>(eventBus, Change.Of<QueueJob>());
        Tell<EncodingStartedEvent>(eventBus, Change.Of<QueueJob>());
        Tell<EncodingProgressUpdatedEvent>(eventBus, Change.Of<EncodingProgressUpdatedEvent>());
    }

    private void Tell<TEvent>(IEventBus eventBus, Change change)
        where TEvent : IEvent =>
        Track(eventBus.Subscribe<TEvent>((_, _) => _publisher.ToEveryone(change)));
}
