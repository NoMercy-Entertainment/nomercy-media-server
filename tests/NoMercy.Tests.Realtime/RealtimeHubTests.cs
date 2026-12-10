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
using NoMercy.Realtime;
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Features;
using NoMercy.Realtime.Guests;
using NoMercy.Realtime.Resync;
using NoMercy.Realtime.Rooms;
using NoMercy.Rune;
using NoMercy.Rune.Engine;
using NoMercy.Rune.Realtime;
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

        public string Kind => "music-session";

        public Task<RealtimeReply> Handle(RealtimeCaller caller, Envelope envelope)
        {
            Got.Add(envelope);
            return Task.FromResult(RealtimeReply.Accepted());
        }
    }

    private readonly Mock<IGroupManager> _groups = new();
    private readonly Mock<HubCallerContext> _context = new();
    private readonly VersionStore _versions = new(new RealtimeOptions());
    private readonly RealtimeConnections _connections = new();
    private readonly Seek _seek = new();

    public RealtimeHubTests()
    {
        _context.SetupGet(context => context.ConnectionId).Returns("connection-1");
    }

    private RealtimeHub Hub(RealtimeCaller? caller) =>
        new(new FixedCallers(caller), new RoomRights([]), _versions, _connections, [_seek])
        {
            Context = _context.Object,
            Groups = _groups.Object,
        };

    private void Joined(string room, Times times) =>
        _groups.Verify(groups => groups.AddToGroupAsync("connection-1", room, It.IsAny<CancellationToken>()), times);

    private static RealtimeCaller Member(Guid id) => RealtimeCaller.Member(id, "device-1", isOwner: false);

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
    public async Task Join_adds_the_rooms_the_caller_may_join_and_refuses_the_others()
    {
        string reply = await Hub(Member(Me)).Join(RuneJson.Write(new[] { RoomNames.Page("/pages/home"), RoomNames.User(Other) }));

        Joined(RoomNames.Page("/pages/home"), Times.Once());
        Joined(RoomNames.User(Other), Times.Never());
        reply.Should().Contain("\"status\":\"refused\"").And.Contain(RoomNames.User(Other));
    }

    [Fact]
    public async Task Leave_takes_the_connection_out_of_the_rooms()
    {
        await Hub(Member(Me)).Leave(RuneJson.Write(new[] { RoomNames.Page("/pages/home") }));

        _groups.Verify(
            groups => groups.RemoveFromGroupAsync("connection-1", RoomNames.Page("/pages/home"), It.IsAny<CancellationToken>()),
            Times.Once
        );
    }

    [Fact]
    public async Task Resync_answers_the_missed_messages_of_the_rooms_the_caller_may_read()
    {
        _versions.Stamp(new() { Topic = RoomNames.User(Me), Event = "one" });
        _versions.Stamp(new() { Topic = RoomNames.User(Me), Event = "two" });
        _versions.Stamp(new() { Topic = RoomNames.User(Other), Event = "secret" });

        string reply = await Hub(Member(Me)).Resync(
            RuneJson.Write(new Dictionary<string, long> { [RoomNames.User(Me)] = 1, [RoomNames.User(Other)] = 0 })
        );

        reply.Should().Contain("\"event\":\"two\"").And.NotContain("one").And.NotContain("secret");
    }

    [Fact]
    public async Task Send_routes_a_command_to_the_feature_of_its_room_kind()
    {
        string reply = await Hub(Member(Me)).Send(
            RuneJson.Write(new Envelope { Topic = RoomNames.MusicSession("s-1"), Event = "seek" })
        );

        reply.Should().Be("{\"status\":\"accepted\"}");
        _seek.Got.Should().ContainSingle(envelope => envelope.Event == "seek");
    }

    [Fact]
    public async Task Send_to_a_room_kind_no_feature_handles_is_refused()
    {
        string reply = await Hub(Member(Me)).Send(RuneJson.Write(new Envelope { Topic = RoomNames.Dashboard, Event = "x" }));

        reply.Should().Contain("\"status\":\"refused\"");
    }

    [Fact]
    public async Task A_revoked_guest_leaves_its_rooms_at_once_is_closed_and_cannot_join_again()
    {
        Mock<IHubContext<RealtimeHub>> hub = new();
        hub.SetupGet(context => context.Groups).Returns(_groups.Object);
        RealtimeCaller guest = RealtimeCaller.Guest("grant-1", "party-7");
        RealtimeHub realtime = new(
            new FixedCallers(guest),
            new RoomRights([new PartyRooms()]),
            _versions,
            _connections,
            []
        )
        {
            Context = _context.Object,
            Groups = _groups.Object,
        };
        string room = RoomNames.Plugin("watch-party", "party:party-7");
        await realtime.OnConnectedAsync();
        await realtime.Join(RuneJson.Write(new[] { room }));

        await new GuestRevocation(_connections, hub.Object).Revoke("grant-1");
        string again = await realtime.Join(RuneJson.Write(new[] { room }));

        _groups.Verify(groups => groups.RemoveFromGroupAsync("connection-1", room, It.IsAny<CancellationToken>()), Times.Once);
        _context.Verify(context => context.Abort(), Times.Once);
        again.Should().Contain("\"status\":\"refused\"");
    }

    private sealed class PartyRooms : IPluginRoomAccess
    {
        public string PluginId => "watch-party";

        public bool CanJoin(RealtimeCaller caller, string room) => room == $"party:{caller.PartyId}";
    }
}
