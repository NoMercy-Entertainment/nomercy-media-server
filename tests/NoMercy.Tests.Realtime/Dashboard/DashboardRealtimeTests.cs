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
using NoMercy.Realtime;
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Dashboard;
using NoMercy.Realtime.Features;
using NoMercy.Realtime.Rooms;
using NoMercy.Rune.Realtime;
using NoMercy.Tests.Realtime.Fakes;
using Xunit;

namespace NoMercy.Tests.Realtime.Dashboard;

[Trait("Category", "Unit")]
public sealed class DashboardRealtimeTests
{
    private const string Connection = "connection-1";

    private static readonly Guid Me = Guid.Parse("00000000-0000-4000-8000-000000000001");

    private readonly CountedWatcher _watcher = new();
    private readonly Mock<IGroupManager> _groups = new();
    private readonly RealtimeConnections _connections;
    private readonly DashboardRealtime _feature;
    private readonly RealtimeCaller _manager = RealtimeCaller.Member(
        Me,
        "device-1",
        TestRoles.ManagerAndViewer
    );

    public DashboardRealtimeTests()
    {
        _connections = new([_watcher]);
        Mock<IHubContext<RealtimeHub>> hub = new();
        hub.SetupGet(context => context.Groups).Returns(_groups.Object);
        _feature = new(hub.Object, _connections);

        OpenConnection.Of(_connections, Connection, _manager);
    }

    private static Envelope Request(string room, string eventName) =>
        new() { Topic = room, Event = eventName };

    private Task<RealtimeReply> Send(string room, string eventName) =>
        _feature.Handle(_manager, Connection, Request(room, eventName));

    private void InGroup(Times times) =>
        _groups.Verify(
            groups =>
                groups.AddToGroupAsync(
                    Connection,
                    RoomNames.DashboardResources,
                    It.IsAny<CancellationToken>()
                ),
            times
        );

    [Fact]
    public async Task ResourcesStart_PutsTheConnectionInTheResourcesRoom_AndTheRoomIsWatched()
    {
        RealtimeReply reply = await Send(
            RoomNames.DashboardResources,
            DashboardEvents.ResourcesStart
        );

        reply.Status.Should().Be(RealtimeReply.Accepted().Status);
        InGroup(Times.Once());
        _watcher.Watches.Should().Be(1);
    }

    [Fact]
    public async Task ResourcesStart_ASecondTime_DoesNotWatchTheRoomAgain()
    {
        await Send(RoomNames.DashboardResources, DashboardEvents.ResourcesStart);
        await Send(RoomNames.DashboardResources, DashboardEvents.ResourcesStart);

        _watcher.Watches.Should().Be(1);
        _watcher.Unwatches.Should().Be(0);
    }

    [Fact]
    public async Task ResourcesStop_TakesTheConnectionOut_AndTheLastLeaveReachesTheWatcher()
    {
        await Send(RoomNames.DashboardResources, DashboardEvents.ResourcesStart);

        RealtimeReply reply = await Send(
            RoomNames.DashboardResources,
            DashboardEvents.ResourcesStop
        );

        reply.Status.Should().Be(RealtimeReply.Accepted().Status);
        _groups.Verify(
            groups =>
                groups.RemoveFromGroupAsync(
                    Connection,
                    RoomNames.DashboardResources,
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
        _watcher.Unwatches.Should().Be(1);
    }

    [Theory]
    [InlineData(RoomNames.DashboardLogs, DashboardEvents.ResourcesStart)]
    [InlineData(RoomNames.Dashboard, DashboardEvents.ResourcesStop)]
    [InlineData(RoomNames.DashboardResources, "resources.pause")]
    public async Task ARequestOutsideTheResourcesRoom_IsRefusedAsUnknown_AndJoinsNothing(
        string room,
        string eventName
    )
    {
        RealtimeReply reply = await Send(room, eventName);

        reply.Problem!.Status.Should().Be(404);
        InGroup(Times.Never());
        _watcher.Watches.Should().Be(0);
    }

    [Theory]
    [InlineData(DashboardEvents.ResourcesStart)]
    [InlineData(DashboardEvents.ResourcesStop)]
    public void TheRequests_NeedTheRightTheOldHubChecked(string eventName)
    {
        RequestRights
            .KeyOf(RoomNames.Dashboard, eventName)
            .Should()
            .Be(MediaPermissionKeys.ServerStatus);
    }

    [Theory]
    [InlineData(DashboardEvents.ResourcesStart)]
    [InlineData(DashboardEvents.ResourcesStop)]
    public void ARequestOfAPlainUser_IsRefusedWithForbidden_AndAManagerPasses(string eventName)
    {
        RealtimeCaller plain = RealtimeCaller.Member(Me, "device-1", TestRoles.Viewer);
        Envelope request = Request(RoomNames.DashboardResources, eventName);

        RequestRights.RefusalFor(plain, request)!.Problem!.Status.Should().Be(403);
        RequestRights.RefusalFor(_manager, request).Should().BeNull();
    }
}
