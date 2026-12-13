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
using Microsoft.Extensions.Logging.Abstractions;
using NoMercy.Api.DTOs.Encoding;
using NoMercy.Api.EventHandlers;
using NoMercy.Authorization;
using NoMercy.Events;
using NoMercy.Events.Encoding;
using NoMercy.Networking.Messaging;
using NoMercy.Realtime;
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Rooms;
using NoMercy.Service.Dashboard;

namespace NoMercy.Tests.Service.Dashboard;

[Trait("Category", "Unit")]
public sealed class DashboardJourneyTests
{
    private const string DashboardHub = "dashboardHub";
    private const string ResourceUpdate = "ResourceUpdate";
    private const string Connection = "connection-1";

    private static readonly Guid Me = Guid.Parse("00000000-0000-4000-8000-000000000001");

    private static readonly IReadOnlySet<string> ManagerRights = MediaRole
        .Manager.Keys.Union(MediaRole.Viewer.Keys)
        .ToHashSet(StringComparer.Ordinal);

    private readonly Mock<IClientMessenger> _old = new();
    private readonly Mock<IRealtimePublisher> _realtime = new();
    private readonly object _load = new { cpu = 12 };

    private DashboardMirror Mirror() => new(_old.Object, _realtime.Object);

    // A broadcast whose start sends one load tick, as the monitor's first tick does.
    private (HeldBroadcast Resources, RealtimeConnections Connections) Wired()
    {
        DashboardMirror mirror = Mirror();
        HeldBroadcast resources = new(
            () => _ = mirror.SendToModerators(ResourceUpdate, DashboardHub, _load),
            () => { },
            () => 0
        );

        return (resources, new([resources.For(RoomNames.DashboardResources)]));
    }

    private static void Open(RealtimeConnections connections, RealtimeCaller caller)
    {
        Mock<HubCallerContext> context = new();
        context.SetupGet(hub => hub.ConnectionId).Returns(Connection);
        connections.Open(context.Object, caller);
    }

    [Fact]
    public void AUserWithTheRight_JoinsTheResourcesRoom_AndGetsOneResourceUpdate()
    {
        (_, RealtimeConnections connections) = Wired();
        RealtimeCaller manager = RealtimeCaller.Member(Me, "device-1", ManagerRights);
        Open(connections, manager);

        new RoomRights([]).CanJoin(manager, RoomNames.DashboardResources).Should().BeTrue();
        connections.Joined(Connection, RoomNames.DashboardResources);

        _old.Verify(old => old.SendToModerators(ResourceUpdate, DashboardHub, _load), Times.Once);
        _realtime.Verify(
            realtime => realtime.ToRoom(RoomNames.DashboardResources, ResourceUpdate, _load),
            Times.Once
        );
    }

    [Fact]
    public void APlainUser_IsRefusedTheDashboardRooms_AndNoLoadIsSent()
    {
        (_, RealtimeConnections connections) = Wired();
        RealtimeCaller plain = RealtimeCaller.Member(Me, "device-1", MediaRole.Viewer.Keys);
        Open(connections, plain);
        RoomRights rights = new([]);

        foreach (
            string room in new[]
            {
                RoomNames.Dashboard,
                RoomNames.DashboardResources,
                RoomNames.DashboardLogs,
            }
        )
            rights.CanJoin(plain, room).Should().BeFalse();

        _old.VerifyNoOtherCalls();
        _realtime.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task AnEncodingProgressEvent_ReachesTheOldHubAndTheDashboardRoom_OnceEach()
    {
        InMemoryEventBus bus = new();
        using SignalREncodingEventHandler handler = new(
            NullLogger<SignalREncodingEventHandler>.Instance,
            bus,
            Mirror()
        );

        await bus.PublishAsync(new EncodingProgressUpdatedEvent { JobId = 7, Percentage = 42.5 });

        _old.Verify(
            old =>
                old.SendToModerators(
                    "EncodingProgress",
                    DashboardHub,
                    It.Is<object>(data => IsProgressOfJob(data, 7))
                ),
            Times.Once
        );
        _realtime.Verify(
            realtime =>
                realtime.ToRoom(
                    RoomNames.Dashboard,
                    "EncodingProgress",
                    It.Is<object>(data => IsProgressOfJob(data, 7))
                ),
            Times.Once
        );
    }

    private static bool IsProgressOfJob(object data, int jobId) =>
        data is EncodingProgressDto progress && progress.Id == jobId;
}
