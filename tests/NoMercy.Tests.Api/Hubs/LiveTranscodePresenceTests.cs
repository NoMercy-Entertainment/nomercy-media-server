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
using Moq;
using NoMercy.Authorization;
using NoMercy.Encoder.LiveTranscode;
using NoMercy.Realtime;
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Rooms;
using NoMercy.Service.Realtime;
using Xunit;

namespace NoMercy.Tests.Api.Hubs;

[Trait("Category", "Unit")]
public class LiveTranscodePresenceTests
{
    private readonly Mock<ILiveSessionPresenceTracker> _tracker = new();
    private readonly RealtimeConnections _connections;

    public LiveTranscodePresenceTests()
    {
        _connections = new([], [new LiveTranscodePresence(_tracker.Object)]);
        Mock<HubCallerContext> context = new();
        context.SetupGet(c => c.ConnectionId).Returns("c-1");
        _connections.Open(
            context.Object,
            RealtimeCaller.Member(Guid.NewGuid(), "device-1", MediaRole.Owner.Keys)
        );
    }

    [Fact]
    public void Close_OfAConnectionInATranscodeRoom_TellsTheTrackerTheConnectionClosed()
    {
        _connections.Joined("c-1", RoomNames.Transcode("live-1"));

        _connections.Close("c-1");

        _tracker.Verify(tracker => tracker.OnConnectionClosed("c-1"), Times.Once);
    }

    [Fact]
    public void Close_OfAConnectionInATranscodeRoom_DoesNotUnsubscribeItFirst()
    {
        _connections.Joined("c-1", RoomNames.Transcode("live-1"));

        _connections.Close("c-1");

        _tracker.Verify(
            tracker => tracker.OnUnsubscribed(It.IsAny<string>(), It.IsAny<string>()),
            Times.Never
        );
    }
}
