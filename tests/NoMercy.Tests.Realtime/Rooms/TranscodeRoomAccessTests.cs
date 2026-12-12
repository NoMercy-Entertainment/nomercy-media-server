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
using NoMercy.Realtime.Rooms;
using Xunit;

namespace NoMercy.Tests.Realtime.Rooms;

[Trait("Category", "Unit")]
public sealed class TranscodeRoomAccessTests
{
    private static readonly Guid Me = Guid.Parse("00000000-0000-4000-8000-000000000001");
    private static readonly Guid Other = Guid.Parse("00000000-0000-4000-8000-000000000002");

    private sealed class Sessions : ITranscodeSessions
    {
        public string? OwnerOf(string sessionId) =>
            sessionId switch
            {
                "live-1" => Me.ToString(),
                _ => null,
            };
    }

    private sealed class Presence : IRoomPresence
    {
        public List<string> Log { get; } = [];

        public string Kind => RoomNames.TranscodeKind;

        public void Joined(string connectionId, string room) =>
            Log.Add($"joined {connectionId} {room}");

        public void Left(string connectionId, string room) =>
            Log.Add($"left {connectionId} {room}");

        public void Closed(string connectionId) => Log.Add($"closed {connectionId}");
    }

    private static RoomRights Rights() => new([], [new TranscodeRoomAccess(new Sessions())]);

    private static RealtimeCaller Member(Guid id) =>
        RealtimeCaller.Member(id, "device-1", TestRoles.Owner);

    [Fact]
    public void Only_the_owner_of_a_live_session_joins_its_room()
    {
        string room = RoomNames.Transcode("live-1");

        Rights().CanJoin(Member(Me), room).Should().BeTrue();
        Rights().CanJoin(Member(Other), room).Should().BeFalse();
        Rights().CanJoin(RealtimeCaller.Guest("grant-1", "party-7"), room).Should().BeFalse();
        Rights().CanJoin(Member(Me), RoomNames.Transcode("live-2")).Should().BeFalse();
    }

    [Fact]
    public void A_transcode_room_is_refused_while_no_session_service_is_wired()
    {
        new RoomRights([]).CanJoin(Member(Me), RoomNames.Transcode("live-1")).Should().BeFalse();
    }

    [Fact]
    public void Presence_hears_a_join_a_leave_and_the_close_of_a_connection()
    {
        Presence presence = new();
        RealtimeConnections connections = new([], [presence]);
        Mock<HubCallerContext> context = new();
        context.SetupGet(c => c.ConnectionId).Returns("c-1");
        connections.Open(context.Object, Member(Me));

        connections.Joined("c-1", RoomNames.Transcode("live-1"));
        connections.Left("c-1", RoomNames.Transcode("live-1"));
        connections.Joined("c-1", RoomNames.Transcode("live-2"));
        connections.Close("c-1");

        presence
            .Log.Should()
            .Equal(
                "joined c-1 transcode:live-1",
                "left c-1 transcode:live-1",
                "joined c-1 transcode:live-2",
                "closed c-1"
            );
    }
}
