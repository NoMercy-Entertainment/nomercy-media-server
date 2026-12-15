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

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Newtonsoft.Json.Linq;
using NoMercy.Realtime;
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Devices;
using NoMercy.Realtime.Rooms;
using NoMercy.Realtime.Transfer;
using NoMercy.Rune.Realtime;
using NoMercy.Tests.Realtime.Fakes;
using Xunit;

namespace NoMercy.Tests.Realtime.Devices;

[Trait("Category", "Unit")]
public sealed class DeviceRealtimeTests
{
    private static readonly Guid Me = Guid.Parse("00000000-0000-4000-8000-000000000001");
    private const string Tv = "device-tv";

    private readonly RecordingPublisher _publisher = new();
    private readonly FakeTimeProvider _time = new(
        new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero)
    );
    private readonly DeviceRegistry _devices;
    private readonly DeviceRealtime _feature;

    public DeviceRealtimeTests()
    {
        DeviceUplink uplink = new(
            new FakeAccountDevices(),
            _store,
            new RealtimeOptions(),
            _time,
            NullLogger<DeviceUplink>.Instance
        );
        _devices = new(_publisher, _time, _store, uplink, NullLogger<DeviceRegistry>.Instance);
        TransferCoordinator transfers = new(
            _devices,
            new([]),
            _publisher,
            new RecordingOldHub(),
            new RealtimeOptions(),
            _time
        );
        _feature = new(_devices, transfers);
    }

    private readonly FakeDeviceStore _store = new();
    private static readonly Guid Other = Guid.Parse("00000000-0000-4000-8000-000000000002");

    [Fact]
    public async Task A_hello_writes_the_device_row_with_its_kinds()
    {
        await _devices.Connected(OnTv);
        await Hello(TvHello());

        StoredDevice row = _store.Rows[Tv];
        row.OwnerId.Should().Be(Me);
        row.Kind.Should().Be("tv");
        row.Kinds.Should().Equal("music", "video");
        row.SpeaksRealtime.Should().BeTrue();
    }

    [Fact]
    public async Task A_failed_row_write_still_accepts_the_hello_and_tells_the_owner()
    {
        _store.Fails = true;
        await _devices.Connected(OnTv);

        RealtimeReply reply = await Hello(TvHello());

        reply.Status.Should().Be("accepted");
        _publisher.Of(DeviceEvents.Online).Should().ContainSingle();
    }

    [Fact]
    public async Task An_offline_device_is_read_from_its_row()
    {
        _store.OldClient("device-old", Me);

        DeviceRegistry.KnownDevice? known = await _devices.Load("device-old");

        known!.IsOnline.Should().BeFalse();
        known.OwnerId.Should().Be(Me);
        known.Kinds.Should().Equal("music", "video");
        known.IsOldClient.Should().BeTrue();
    }

    [Fact]
    public async Task The_list_holds_the_owners_devices_that_can_run_the_kind_with_presence()
    {
        await _devices.Connected(OnTv);
        await Hello(TvHello());
        _store.OldClient("device-old", Me);
        _store.Rows["device-speaker"] = new(
            "device-speaker",
            Me,
            "Kitchen",
            "speaker",
            ["music"],
            true,
            null
        );
        _store.Rows["device-theirs"] = new(
            "device-theirs",
            Other,
            "Theirs",
            "tv",
            ["music", "video"],
            true,
            null
        );

        IReadOnlyList<DeviceRegistry.ListedDevice> video = await _devices.For(Me, "video");

        video.Select(device => device.Id).Should().BeEquivalentTo([Tv, "device-old"]);
        video.Single(device => device.Id == Tv).Online.Should().BeTrue();
        video.Single(device => device.Id == "device-old").Online.Should().BeFalse();
        (await _devices.For(Me, null)).Should().HaveCount(3);
    }

    // compat: an old client (no hello, old columns only) is listed and keeps its DeviceId.
    [Fact]
    public async Task An_old_client_without_a_hello_is_listed_under_its_own_device_id()
    {
        _store.OldClient("8f1c2d3e-old-client-id", Me);

        DeviceRegistry.ListedDevice listed = (await _devices.For(Me, "music"))
            .Should()
            .ContainSingle()
            .Subject;

        listed.Id.Should().Be("8f1c2d3e-old-client-id");
        listed.Kind.Should().Be("tv");
    }

    private static RealtimeCaller OnTv => RealtimeCaller.Member(Me, Tv, TestRoles.Viewer);

    // The hello the kmp app sends (DeviceHello.kt deviceHelloOf for a TV).
    internal static JObject TvHello() =>
        JObject.Parse(
            """
            {
              "name": "Living room TV", "kind": "tv",
              "app": { "platform": "android-tv", "version": "1.0.187" },
              "lan": { "ip": "192.168.2.21", "port": 7700 },
              "capabilities": {
                "screen": true,
                "audio": { "codecs": ["aac", "flac"], "channels": 6 },
                "input": ["dpad", "voice"],
                "kinds": ["music", "video"],
                "video": { "maxHeight": 2160, "hdr": ["hdr10"], "codecs": ["h264", "hevc"] },
                "castTarget": true
              }
            }
            """
        );

    private Task<RealtimeReply> Hello(JObject payload) =>
        _feature.Handle(
            OnTv,
            "connection-tv",
            new Envelope
            {
                Topic = RoomNames.Device(Tv),
                Event = DeviceEvents.Hello,
                Payload = payload,
                Version = 0,
            }
        );

    private Task<RealtimeReply> State(RealtimeCaller caller, string deviceId) =>
        _feature.Handle(
            caller,
            "connection-tv",
            new Envelope
            {
                Topic = RoomNames.Device(deviceId),
                Event = DeviceEvents.State,
                Payload = JObject.Parse("""{ "foreground": true, "screenOn": false }"""),
                Version = 0,
            }
        );

    [Fact]
    public async Task A_device_state_is_kept_and_told_to_the_owners_room()
    {
        await _devices.Connected(OnTv);
        await Hello(TvHello());

        RealtimeReply reply = await State(OnTv, Tv);

        reply.Status.Should().Be("accepted");
        _devices.Find(Tv)!.Foreground.Should().BeTrue();
        _devices.Find(Tv)!.ScreenOn.Should().BeFalse();
        RecordingPublisher.Sent told = _publisher
            .Of(DeviceEvents.State)
            .Should()
            .ContainSingle()
            .Subject;
        told.Room.Should().Be(RoomNames.User(Me));
        told.Payload!["deviceId"]!.Value<string>().Should().Be(Tv);
        told.Payload["foreground"]!.Value<bool>().Should().BeTrue();
        told.Payload["screenOn"]!.Value<bool>().Should().BeFalse();
    }

    [Fact]
    public async Task A_device_cannot_tell_the_state_of_another_device()
    {
        await _devices.Connected(OnTv);
        await Hello(TvHello());

        RealtimeReply reply = await State(
            RealtimeCaller.Member(Me, "device-phone", TestRoles.Viewer),
            Tv
        );

        reply.Status.Should().Be("refused");
        _devices.Find(Tv)!.Foreground.Should().BeFalse();
        _publisher.Of(DeviceEvents.State).Should().BeEmpty();
    }

    [Fact]
    public async Task A_valid_hello_is_accepted_and_the_device_is_described()
    {
        await _devices.Connected(OnTv);

        RealtimeReply reply = await Hello(TvHello());

        reply.Status.Should().Be("accepted");
        _devices.Find(Tv)!.Hello!.Capabilities!.Kinds.Should().Equal("music", "video");
    }

    [Theory]
    [InlineData("kind", "fridge")]
    [InlineData("name", "")]
    public async Task A_hello_with_a_bad_field_is_refused_with_that_field(
        string field,
        string value
    )
    {
        JObject hello = TvHello();
        hello[field] = value;

        RealtimeReply reply = await Hello(hello);

        reply.Status.Should().Be("refused");
        reply.Problem!.Status.Should().Be(400);
        reply.Problem.Detail.Should().Be(field);
        _devices.Find(Tv)?.Hello.Should().BeNull();
    }

    [Fact]
    public async Task A_hello_without_session_kinds_is_refused()
    {
        JObject hello = TvHello();
        hello["capabilities"]!["kinds"] = new JArray();

        RealtimeReply reply = await Hello(hello);

        reply.Problem!.Detail.Should().Be("capabilities.kinds");
    }

    [Fact]
    public async Task A_described_device_is_online_in_its_owners_room()
    {
        await _devices.Connected(OnTv);
        await Hello(TvHello());

        RecordingPublisher.Sent online = _publisher
            .Of(DeviceEvents.Online)
            .Should()
            .ContainSingle()
            .Subject;
        online.Room.Should().Be(RoomNames.User(Me));
        online.Payload!["deviceId"]!.Value<string>().Should().Be(Tv);
        online.Payload["name"]!.Value<string>().Should().Be("Living room TV");
        online.Payload["kind"]!.Value<string>().Should().Be("tv");
        online.Payload["kinds"]!.Values<string>().Should().Equal("music", "video");
        online.Payload["lan"]!["ip"]!.Value<string>().Should().Be("192.168.2.21");
        online.Payload["lan"]!["port"]!.Value<int>().Should().Be(7700);
    }

    [Fact]
    public async Task A_device_goes_offline_only_when_its_last_connection_closes()
    {
        await _devices.Connected(OnTv);
        await _devices.Connected(OnTv);
        await Hello(TvHello());

        await _devices.Disconnected(OnTv);
        _publisher.Of(DeviceEvents.Offline).Should().BeEmpty();

        _time.Advance(TimeSpan.FromMinutes(1));
        await _devices.Disconnected(OnTv);

        RecordingPublisher.Sent offline = _publisher
            .Of(DeviceEvents.Offline)
            .Should()
            .ContainSingle()
            .Subject;
        offline.Room.Should().Be(RoomNames.User(Me));
        offline.Payload!["deviceId"]!.Value<string>().Should().Be(Tv);
        offline.Payload["lastSeen"]!.ToObject<DateTimeOffset>().Should().Be(_time.GetUtcNow());
    }

    [Fact]
    public async Task A_member_owns_only_their_own_connected_devices()
    {
        await _devices.Connected(OnTv);

        _devices
            .Owns(RealtimeCaller.Member(Me, "device-phone", TestRoles.Viewer), Tv)
            .Should()
            .BeTrue();
        _devices
            .Owns(
                RealtimeCaller.Member(
                    Guid.Parse("00000000-0000-4000-8000-000000000002"),
                    "x",
                    TestRoles.Viewer
                ),
                Tv
            )
            .Should()
            .BeFalse();
        _devices.Owns(RealtimeCaller.Guest("grant-1", "party-1"), Tv).Should().BeFalse();
    }

    [Fact]
    public async Task OnlineOf_ListsOnlyTheOwnersDevicesWithAnOpenConnection()
    {
        await _devices.Connected(OnTv);
        await _devices.Connected(RealtimeCaller.Member(Me, "device-phone", TestRoles.Viewer));
        await _devices.Disconnected(RealtimeCaller.Member(Me, "device-phone", TestRoles.Viewer));
        await _devices.Connected(RealtimeCaller.Member(Other, "device-other", TestRoles.Viewer));

        _devices.OnlineOf(Me).Should().Equal(Tv);
    }

    [Fact]
    public async Task An_unknown_device_event_is_refused()
    {
        RealtimeReply reply = await _feature.Handle(
            OnTv,
            "connection-tv",
            new Envelope { Topic = RoomNames.Device(Tv), Event = "device.nope" }
        );

        reply.Problem!.Status.Should().Be(404);
    }
}
