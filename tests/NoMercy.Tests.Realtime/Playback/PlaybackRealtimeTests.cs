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

using Newtonsoft.Json.Linq;
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Playback;
using NoMercy.Realtime.Rooms;
using NoMercy.Rune.Realtime;
using NoMercy.Tests.Realtime.Fakes;
using Xunit;

namespace NoMercy.Tests.Realtime.Playback;

[Trait("Category", "Unit")]
public sealed class PlaybackRealtimeTests
{
    private static readonly Guid Me = Guid.Parse("00000000-0000-4000-8000-000000000001");
    private static readonly Guid Other = Guid.Parse("00000000-0000-4000-8000-000000000002");
    private const string Party = "party-7";

    private sealed class RecordingCommands : IPlaybackCommands
    {
        public List<PlaybackCall> Calls { get; } = [];
        public PlaybackResult Answer { get; set; } = new(200);

        public Task<PlaybackResult> Run(PlaybackKind kind, PlaybackCall call)
        {
            Calls.Add(call);
            return Task.FromResult(Answer);
        }
    }

    private sealed class Hosts(Guid? host) : IPartyHosts
    {
        public Guid? HostOf(string partyId) =>
            partyId switch
            {
                Party => host,
                _ => null,
            };
    }

    private readonly RecordingCommands _commands = new();
    private readonly RecordingPublisher _publisher = new();

    private PlaybackRealtime Feature(PlaybackKind kind, Guid? host = null) =>
        new(kind, _commands, new Hosts(host), _publisher);

    private static RoomRights Rights() =>
        new(
            [],
            [
                new SessionRoomAccess(RoomNames.VideoSessionKind),
                new SessionRoomAccess(RoomNames.MusicSessionKind),
            ]
        );

    private static RealtimeCaller Member(Guid id) => RealtimeCaller.Member(id, "device-1", false);

    private static Envelope Request(string topic, string @event, JToken? payload = null) =>
        new()
        {
            Topic = topic,
            Event = @event,
            Payload = payload,
        };

    [Theory]
    [InlineData("video")]
    [InlineData("music")]
    public async Task A_member_request_acts_on_their_own_session_only(string which)
    {
        PlaybackKind kind = KindOf(which);
        string method = kind.Methods.Keys.First();

        RealtimeReply mine = await Feature(kind)
            .Handle(Member(Me), "c-1", Request(Room(kind, Me.ToString()), method));
        RealtimeReply theirs = await Feature(kind)
            .Handle(Member(Other), "c-2", Request(Room(kind, Me.ToString()), method));

        mine.Status.Should().Be("accepted");
        theirs.Status.Should().Be("refused");
        _commands.Calls.Should().ContainSingle().Which.OwnerId.Should().Be(Me);
    }

    [Theory]
    [InlineData("video")]
    [InlineData("music")]
    public void A_member_cannot_join_the_session_room_of_another_user(string which)
    {
        string room = Room(KindOf(which), Me.ToString());

        Rights().CanJoin(Member(Me), room).Should().BeTrue();
        Rights().CanJoin(Member(Other), room).Should().BeFalse();
    }

    [Theory]
    [InlineData("video")]
    [InlineData("music")]
    public void A_guest_joins_only_the_session_room_of_its_own_party(string which)
    {
        PlaybackKind kind = KindOf(which);
        RealtimeCaller guest = RealtimeCaller.Guest("grant-1", Party);

        Rights().CanJoin(guest, Room(kind, Party)).Should().BeTrue();
        Rights().CanJoin(guest, Room(kind, "party-8")).Should().BeFalse();
        Rights().CanJoin(guest, Room(kind, Me.ToString())).Should().BeFalse();
    }

    [Fact]
    public async Task A_guest_request_acts_on_the_session_of_the_party_host()
    {
        PlaybackKind kind = PlaybackKind.Video;
        RealtimeCaller guest = RealtimeCaller.Guest("grant-1", Party);

        RealtimeReply reply = await Feature(kind, host: Me)
            .Handle(guest, "c-9", Request(Room(kind, Party), "video.SetTime"));

        reply.Status.Should().Be("accepted");
        _commands.Calls.Should().ContainSingle().Which.OwnerId.Should().Be(Me);
    }

    public static IEnumerable<object[]> RequestsOutsideTheWatchParty()
    {
        string[] watchParty = ["SetTime", "GetStateCommand", "PlaybackCommand"];

        foreach (
            (string which, PlaybackKind kind) in new[]
            {
                ("video", PlaybackKind.Video),
                ("music", PlaybackKind.Music),
            }
        )
        foreach (string @event in kind.Methods.Keys)
            if (!watchParty.Contains(@event[(@event.IndexOf('.') + 1)..]))
                yield return [which, @event];
    }

    [Theory]
    [MemberData(nameof(RequestsOutsideTheWatchParty))]
    public async Task A_guest_cannot_use_a_request_that_writes_the_hosts_account(
        string which,
        string @event
    )
    {
        PlaybackKind kind = KindOf(which);
        RealtimeCaller guest = RealtimeCaller.Guest("grant-1", Party);

        RealtimeReply reply = await Feature(kind, host: Me)
            .Handle(guest, "c-9", Request(Room(kind, Party), @event));

        reply.Problem!.Status.Should().Be(403);
        _commands.Calls.Should().BeEmpty();
    }

    [Theory]
    [InlineData("video.SetTime")]
    [InlineData("video.GetStateCommand")]
    [InlineData("video.PlaybackCommand")]
    public async Task A_guest_can_use_the_watch_party_requests(string @event)
    {
        PlaybackKind kind = PlaybackKind.Video;
        RealtimeCaller guest = RealtimeCaller.Guest("grant-1", Party);

        RealtimeReply reply = await Feature(kind, host: Me)
            .Handle(guest, "c-9", Request(Room(kind, Party), @event));

        reply.Status.Should().Be("accepted");
        _commands.Calls.Should().ContainSingle().Which.OwnerId.Should().Be(Me);
    }

    [Fact]
    public async Task A_guest_of_a_party_without_a_host_is_refused()
    {
        RealtimeCaller guest = RealtimeCaller.Guest("grant-1", Party);

        RealtimeReply reply = await Feature(PlaybackKind.Music)
            .Handle(
                guest,
                "c-9",
                Request(Room(PlaybackKind.Music, Party), "music.PlaybackCommand")
            );

        reply.Status.Should().Be("refused");
        _commands.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task A_state_the_service_returns_goes_to_the_asking_connection()
    {
        _commands.Answer = new(200, State: new { time = 5 });
        PlaybackKind kind = PlaybackKind.Video;

        await Feature(kind)
            .Handle(Member(Me), "c-1", Request(Room(kind, Me.ToString()), "video.GetStateCommand"));

        _publisher.Of("VideoPlayerState").Should().ContainSingle();
    }

    [Fact]
    public async Task An_unknown_event_and_a_failed_command_are_refused()
    {
        PlaybackKind kind = PlaybackKind.Music;
        _commands.Answer = new(404, "Device was not found for this user.");

        RealtimeReply unknown = await Feature(kind)
            .Handle(Member(Me), "c-1", Request(Room(kind, Me.ToString()), "music.Nothing"));
        RealtimeReply failed = await Feature(kind)
            .Handle(
                Member(Me),
                "c-1",
                Request(Room(kind, Me.ToString()), "music.ChangeDeviceCommand")
            );

        unknown.Status.Should().Be("refused");
        unknown.Problem!.Status.Should().Be(404);
        failed.Status.Should().Be("refused");
        failed.Problem!.Status.Should().Be(404);
    }

    private static PlaybackKind KindOf(string which) =>
        which switch
        {
            "video" => PlaybackKind.Video,
            _ => PlaybackKind.Music,
        };

    private static string Room(PlaybackKind kind, string id) => $"{kind.RoomKind}:{id}";
}
