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
using Newtonsoft.Json.Linq;
using NoMercy.Authorization;
using NoMercy.Realtime;
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Devices;
using NoMercy.Realtime.Features;
using NoMercy.Realtime.Guests;
using NoMercy.Realtime.Resync;
using NoMercy.Realtime.Rooms;
using NoMercy.Rune;
using NoMercy.Rune.Engine;
using NoMercy.Rune.Realtime;
using NoMercy.Tests.Realtime.Fakes;
using Xunit;

namespace NoMercy.Tests.Realtime;

[Trait("Category", "Unit")]
public sealed class RealtimeHubTests
{
    private static readonly Guid Me = Guid.Parse("00000000-0000-4000-8000-000000000001");
    private static readonly Guid Other = Guid.Parse("00000000-0000-4000-8000-000000000002");

    private sealed class FixedCallers(RealtimeCaller? caller) : IRealtimeCallers
    {
        public RealtimeCaller? Of(HubCallerContext context) => caller;
    }

    private sealed class Seek : IRealtimeFeature
    {
        public List<Envelope> Got { get; } = [];

        public string Kind { get; init; } = "music-session";

        public Task<RealtimeReply> Handle(
            RealtimeCaller caller,
            string connectionId,
            Envelope envelope,
            CancellationToken ct = default
        )
        {
            Got.Add(envelope);
            return Task.FromResult(RealtimeReply.Accepted());
        }
    }

    private readonly Mock<IGroupManager> _groups = new();
    private readonly Mock<HubCallerContext> _context = new();
    private readonly VersionStore _versions = VersionStores.CountingFromOne();
    private readonly RealtimeConnections _connections = new();
    private readonly Seek _seek = new();
    private readonly Seek _device = new() { Kind = RoomNames.DeviceKind };
    private readonly DeviceRegistry _devices = Registry(new FakeDeviceStore());

    private static DeviceRegistry Registry(FakeDeviceStore store) =>
        new(
            new RecordingPublisher(),
            TimeProvider.System,
            store,
            new DeviceUplink(
                new FakeAccountDevices(),
                store,
                new RealtimeOptions(),
                TimeProvider.System,
                Microsoft.Extensions.Logging.Abstractions.NullLogger<DeviceUplink>.Instance
            ),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<DeviceRegistry>.Instance
        );

    public RealtimeHubTests()
    {
        _context.SetupGet(context => context.ConnectionId).Returns("connection-1");
    }

    private RealtimeHub Hub(RealtimeCaller? caller) =>
        new(
            new FixedCallers(caller),
            new RoomRights([], [new SessionRoomAccess(RoomNames.MusicSessionKind)]),
            _versions,
            _connections,
            _devices,
            [_seek, _device]
        )
        {
            Context = _context.Object,
            Groups = _groups.Object,
        };

    private void Joined(string room, Times times) =>
        _groups.Verify(
            groups => groups.AddToGroupAsync("connection-1", room, It.IsAny<CancellationToken>()),
            times
        );

    private static RealtimeCaller Member(Guid id) =>
        RealtimeCaller.Member(id, "device-1", TestRoles.Viewer);

    [Fact]
    public async Task A_member_is_in_their_user_device_and_server_rooms_from_the_start()
    {
        await Hub(Member(Me)).OnConnectedAsync();

        Joined(RoomNames.User(Me), Times.Once());
        Joined(RoomNames.Device("device-1"), Times.Once());
        Joined(RoomNames.Server, Times.Once());
    }

    [Fact]
    public async Task A_connection_without_a_caller_is_closed()
    {
        await Hub(null).OnConnectedAsync();

        _context.Verify(context => context.Abort(), Times.Once);
    }

    [Fact]
    public async Task A_plain_user_cannot_join_the_dashboard_rooms_and_a_manager_can()
    {
        string rooms = RuneJson.Write(
            new[] { RoomNames.Dashboard, RoomNames.DashboardResources, RoomNames.DashboardLogs }
        );

        string refused = await Hub(Member(Me)).Join(rooms);

        Joined(RoomNames.Dashboard, Times.Never());
        Joined(RoomNames.DashboardResources, Times.Never());
        Joined(RoomNames.DashboardLogs, Times.Never());
        refused.Should().Contain("\"status\":\"refused\"");

        string accepted = await Hub(
                RealtimeCaller.Member(Other, "device-2", TestRoles.ManagerAndViewer)
            )
            .Join(rooms);

        Joined(RoomNames.Dashboard, Times.Once());
        Joined(RoomNames.DashboardResources, Times.Once());
        Joined(RoomNames.DashboardLogs, Times.Once());
        accepted.Should().NotContain("refused");
    }

    [Fact]
    public async Task Join_adds_the_rooms_the_caller_may_join_and_refuses_the_others()
    {
        string reply = await Hub(Member(Me))
            .Join(
                RuneJson.Write(
                    new[]
                    {
                        RoomNames.Page("/pages/home"),
                        RoomNames.User(Other),
                    }
                )
            );

        Joined(RoomNames.Page("/pages/home"), Times.Once());
        Joined(RoomNames.User(Other), Times.Never());
        reply.Should().Contain("\"status\":\"refused\"").And.Contain(RoomNames.User(Other));
    }

    [Fact]
    public async Task Leave_takes_the_connection_out_of_the_rooms()
    {
        await Hub(Member(Me)).Leave(RuneJson.Write(new[] { RoomNames.Page("/pages/home") }));

        _groups.Verify(
            groups =>
                groups.RemoveFromGroupAsync(
                    "connection-1",
                    RoomNames.Page("/pages/home"),
                    It.IsAny<CancellationToken>()
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task Resync_answers_the_missed_messages_of_the_rooms_the_caller_may_read()
    {
        _versions.Stamp(new() { Topic = RoomNames.User(Me), Event = "one" });
        _versions.Stamp(new() { Topic = RoomNames.User(Me), Event = "two" });
        _versions.Stamp(new() { Topic = RoomNames.User(Other), Event = "secret" });

        string reply = await Hub(Member(Me))
            .Resync(
                RuneJson.Write(
                    new Dictionary<string, long>
                    {
                        [RoomNames.User(Me)] = 1,
                        [RoomNames.User(Other)] = 0,
                    }
                )
            );

        reply.Should().Contain("\"event\":\"two\"").And.NotContain("one").And.NotContain("secret");
    }

    [Fact]
    public async Task Send_routes_a_command_to_the_feature_of_its_room_kind()
    {
        string reply = await Hub(Member(Me))
            .Send(
                RuneJson.Write(
                    new Envelope
                    {
                        Topic = RoomNames.MusicSession(Me.ToString()),
                        Event = "music.PlaybackCommand",
                    }
                )
            );

        reply.Should().Be("{\"status\":\"accepted\"}");
        _seek.Got.Should().ContainSingle(envelope => envelope.Event == "music.PlaybackCommand");
    }

    [Fact]
    public async Task Send_to_a_room_kind_no_feature_handles_is_refused()
    {
        string reply = await Hub(Member(Me))
            .Send(RuneJson.Write(new Envelope { Topic = RoomNames.Dashboard, Event = "x" }));

        reply.Should().Contain("\"status\":\"refused\"");
    }

    [Fact]
    public async Task Send_of_a_request_no_feature_knows_is_refused_with_not_found_before_the_feature()
    {
        string reply = await Hub(Member(Me))
            .Send(
                RuneJson.Write(
                    new Envelope
                    {
                        Topic = RoomNames.MusicSession(Me.ToString()),
                        Event = "music.NoSuchCommand",
                    }
                )
            );

        JObject body = JObject.Parse(reply);
        body.Value<string>("status").Should().Be("refused");
        body["problem"]!.Value<int>("status").Should().Be(404);
        body["problem"]!.Value<string>("title").Should().Be("Unknown request");
        _seek.Got.Should().BeEmpty();
    }

    [Fact]
    public async Task Send_of_a_request_whose_right_the_caller_lacks_is_refused_with_forbidden_before_the_feature()
    {
        RealtimeCaller viewerWithoutControl = RealtimeCaller.Member(
            Me,
            "device-1",
            TestRoles.ViewerWithout(MediaPermissionKeys.PlaybackControl)
        );

        string reply = await Hub(viewerWithoutControl)
            .Send(
                RuneJson.Write(
                    new Envelope
                    {
                        Topic = RoomNames.MusicSession(Me.ToString()),
                        Event = "music.PlaybackCommand",
                    }
                )
            );

        JObject body = JObject.Parse(reply);
        body.Value<string>("status").Should().Be("refused");
        body["problem"]!.Value<int>("status").Should().Be(403);
        body["problem"]!.Value<string>("title").Should().Be(RequestRights.NotHeld);
        _seek.Got.Should().BeEmpty();
    }

    [Fact]
    public async Task A_member_without_the_server_info_right_is_not_added_to_the_server_room()
    {
        RealtimeCaller withoutServerInfo = RealtimeCaller.Member(
            Me,
            "device-1",
            TestRoles.ViewerWithout(MediaPermissionKeys.ServerInfo)
        );

        await Hub(withoutServerInfo).OnConnectedAsync();

        Joined(RoomNames.Server, Times.Never());
        Joined(RoomNames.User(Me), Times.Once());
        Joined(RoomNames.Device("device-1"), Times.Once());
    }

    [Fact]
    public async Task A_connected_device_is_counted_until_it_disconnects()
    {
        RealtimeHub hub = Hub(Member(Me));

        await hub.OnConnectedAsync();
        _devices.Find("device-1")!.Connections.Should().Be(1);

        await hub.OnDisconnectedAsync(null);
        _devices.Find("device-1")!.Connections.Should().Be(0);
    }

    [Fact]
    public async Task A_member_may_send_to_another_of_their_own_devices_but_not_to_someone_elses()
    {
        await _devices.Connected(RealtimeCaller.Member(Me, "device-tv", TestRoles.Viewer));
        await _devices.Connected(RealtimeCaller.Member(Other, "device-theirs", TestRoles.Viewer));

        string mine = await Hub(Member(Me))
            .Send(
                RuneJson.Write(
                    new Envelope
                    {
                        Topic = RoomNames.Device("device-tv"),
                        Event = "transfer.request",
                    }
                )
            );
        string theirs = await Hub(Member(Me))
            .Send(
                RuneJson.Write(
                    new Envelope
                    {
                        Topic = RoomNames.Device("device-theirs"),
                        Event = "transfer.request",
                    }
                )
            );

        mine.Should().Be("{\"status\":\"accepted\"}");
        theirs.Should().Contain("\"status\":\"refused\"").And.Contain("403");
        _device.Got.Should().ContainSingle();
    }

    [Fact]
    public async Task A_revoked_guest_leaves_its_rooms_at_once_is_closed_and_cannot_join_again()
    {
        Mock<IHubContext<RealtimeHub>> hub = new();
        hub.SetupGet(context => context.Groups).Returns(_groups.Object);
        RealtimeCaller guest = RealtimeCaller.Guest("grant-1", "group-7");
        RealtimeHub realtime = new(
            new FixedCallers(guest),
            new RoomRights([new GroupRooms()]),
            _versions,
            _connections,
            _devices,
            []
        )
        {
            Context = _context.Object,
            Groups = _groups.Object,
        };
        string room = RoomNames.Plugin("guest-room", "room:group-7");
        await realtime.OnConnectedAsync();
        await realtime.Join(RuneJson.Write(new[] { room }));

        RecordingPublisher publisher = new();
        await new GuestRevocation(_connections, hub.Object, publisher).Revoke("grant-1");
        string again = await realtime.Join(RuneJson.Write(new[] { room }));

        _groups.Verify(
            groups =>
                groups.RemoveFromGroupAsync("connection-1", room, It.IsAny<CancellationToken>()),
            Times.Once
        );
        _context.Verify(context => context.Abort(), Times.Once);
        again.Should().Contain("\"status\":\"refused\"");
    }

    [Fact]
    public async Task A_revoked_guest_device_hears_transfer_stop_before_it_is_closed_and_a_member_does_not()
    {
        Mock<IHubContext<RealtimeHub>> hub = new();
        hub.SetupGet(context => context.Groups).Returns(_groups.Object);
        Mock<HubCallerContext> memberContext = new();
        memberContext.SetupGet(context => context.ConnectionId).Returns("connection-2");
        RealtimeHub guest = new(
            new FixedCallers(RealtimeCaller.Guest("grant-1", "group-7")),
            new RoomRights([new GroupRooms()]),
            _versions,
            _connections,
            _devices,
            []
        )
        {
            Context = _context.Object,
            Groups = _groups.Object,
        };
        RealtimeHub member = new(
            new FixedCallers(Member(Me)),
            new RoomRights([]),
            _versions,
            _connections,
            _devices,
            []
        )
        {
            Context = memberContext.Object,
            Groups = _groups.Object,
        };
        await guest.OnConnectedAsync();
        await member.OnConnectedAsync();
        RecordingPublisher publisher = new();

        await new GuestRevocation(_connections, hub.Object, publisher).Revoke("grant-1");

        RecordingPublisher.Sent stop = publisher
            .Of("transfer.stop")
            .Should()
            .ContainSingle()
            .Subject;
        stop.Room.Should().Be("connection:connection-1");
        stop.Payload!["transferId"]!.Value<string>().Should().Be("revoke:grant-1");
        stop.Payload["sessionId"]!.Value<string>().Should().Be("grant-1");
    }

    private sealed class GroupRooms : IPluginRoomAccess
    {
        public string PluginId => "guest-room";

        public bool CanJoin(RealtimeCaller caller, string room) => room == $"room:{caller.GroupId}";
    }
}
