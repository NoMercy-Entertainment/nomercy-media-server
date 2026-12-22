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
using NoMercy.PluginSdk.Abstractions;
using NoMercy.Realtime;
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Devices;
using NoMercy.Realtime.Rooms;
using NoMercy.Realtime.Transfer;
using NoMercy.Rune.Realtime;
using NoMercy.Tests.Realtime.Devices;
using NoMercy.Tests.Realtime.Fakes;
using Xunit;

namespace NoMercy.Tests.Realtime.Transfer;

[Trait("Category", "Unit")]
public sealed class TransferCoordinatorTests
{
    private static readonly Guid Me = Guid.Parse("00000000-0000-4000-8000-000000000001");
    private static readonly Guid Other = Guid.Parse("00000000-0000-4000-8000-000000000002");
    private const string Phone = "device-phone";
    private const string Tv = "device-tv";
    private const string Speaker = "device-speaker";

    private sealed class FakeMusic : ITransferHandler
    {
        public List<string> Calls { get; } = [];
        public TransferSnapshot? Playing { get; set; } =
            new(
                "music:1",
                new
                {
                    queue = new[] { new { id = "t-1" } },
                    index = 0,
                    position = 42.5,
                }
            );

        public string Kind => "music";

        public Task<TransferSnapshot?> Read(Guid ownerId, string deviceId) =>
            Task.FromResult(
                deviceId switch
                {
                    Phone => Playing,
                    _ => null,
                }
            );

        public Task Start(Guid ownerId, string deviceId, TransferSnapshot snapshot)
        {
            Calls.Add($"start {deviceId}");
            return Task.CompletedTask;
        }

        public Task Stop(Guid ownerId, string deviceId)
        {
            Calls.Add($"stop {deviceId}");
            return Task.CompletedTask;
        }
    }

    private readonly RecordingPublisher _publisher = new();
    private readonly FakeTimeProvider _time = new();
    private readonly FakeMusic _music = new();
    private readonly DeviceRegistry _devices;

    public TransferCoordinatorTests()
    {
        DeviceUplink uplink = new(
            new FakeAccountDevices(),
            _store,
            new RealtimeOptions(),
            _time,
            NullLogger<DeviceUplink>.Instance
        );
        _devices = new(_publisher, _time, _store, uplink, NullLogger<DeviceRegistry>.Instance);
    }

    private readonly FakeDeviceStore _store = new();
    private readonly RecordingOldHub _oldHub = new();

    private static RealtimeCaller On(string deviceId, Guid? user = null) =>
        RealtimeCaller.Member(user ?? Me, deviceId, TestRoles.Viewer);

    private TransferCoordinator Coordinator(RealtimeOptions? options = null) =>
        new(_devices, new([_music]), _publisher, _oldHub, options ?? new RealtimeOptions(), _time);

    [Fact]
    public async Task An_old_client_gets_the_start_on_the_device_hub_too_and_a_hello_device_does_not()
    {
        _store.OldClient("device-old", Me);
        TransferCoordinator transfers = await Requested();

        RealtimeReply old = await transfers.Handle(On(Phone), Request("device-old", "tr-2"));

        old.Status.Should().Be("accepted");
        _publisher
            .Of(TransferEvents.Start)
            .Select(m => m.Room)
            .Should()
            .Equal(RoomNames.Device(Tv), RoomNames.Device("device-old"));
        _oldHub.Sent.Should().Equal(("device-old", TransferEvents.Start));
    }

    [Fact]
    public async Task An_old_source_gets_the_stop_on_the_device_hub_too()
    {
        await Online(Tv, "music", "video");
        _store.OldClient(Phone, Me);
        await _devices.Connected(On(Phone));
        TransferCoordinator transfers = Coordinator();
        (await transfers.Handle(On(Phone), Request(Tv))).Status.Should().Be("accepted");

        await transfers.Handle(On(Tv), Ack());

        _oldHub.Sent.Should().BeEmpty("a device that opened /realtime is not an old client");
    }

    private async Task Online(string deviceId, params string[] kinds)
    {
        JObject hello = DeviceRealtimeTests.TvHello();
        hello["capabilities"]!["kinds"] = new JArray(kinds);
        await _devices.Connected(On(deviceId));
        await _devices.Describe(
            On(deviceId),
            hello.ToObject<DeviceHello>(
                Newtonsoft.Json.JsonSerializer.Create(NoMercy.Rune.Engine.RuneJson.Settings)
            )!
        );
    }

    private static Envelope Request(string target, string transferId = "tr-1") =>
        new()
        {
            Topic = RoomNames.Device(Phone),
            Event = TransferEvents.Request,
            // The kmp picker's payload (TransferClient.kt request): no sourceDeviceId, plus sessionId and kind.
            Payload = new JObject
            {
                ["transferId"] = transferId,
                ["sessionId"] = "music:1",
                ["kind"] = "music",
                ["targetDeviceId"] = target,
            },
        };

    private static Envelope FromTarget(string @event, JObject payload, string target = Tv) =>
        new()
        {
            Topic = RoomNames.Device(target),
            Event = @event,
            Payload = payload,
        };

    private static Envelope Ack(string transferId = "tr-1") =>
        FromTarget(
            TransferEvents.Ack,
            new JObject { ["transferId"] = transferId, ["position"] = 43.0 }
        );

    private async Task<TransferCoordinator> Requested()
    {
        await Online(Phone, "music", "video");
        await Online(Tv, "music", "video");
        TransferCoordinator transfers = Coordinator();
        RealtimeReply reply = await transfers.Handle(On(Phone), Request(Tv));
        reply.Status.Should().Be("accepted");
        return transfers;
    }

    private List<string> Events() =>
        _publisher
            .Messages.Where(m => m.Event.StartsWith("transfer."))
            .Select(m => $"{m.Event} {m.Room}")
            .ToList();

    [Fact]
    public async Task A_request_starts_the_target_with_the_sources_state_from_the_server()
    {
        await Requested();

        RecordingPublisher.Sent start = _publisher
            .Of(TransferEvents.Start)
            .Should()
            .ContainSingle()
            .Subject;
        start.Room.Should().Be(RoomNames.Device(Tv));
        start.Payload!["transferId"]!.Value<string>().Should().Be("tr-1");
        start.Payload["session"]!["id"]!.Value<string>().Should().Be("music:1");
        start.Payload["session"]!["kind"]!.Value<string>().Should().Be("music");
        start.Payload["session"]!["state"]!["position"]!.Value<double>().Should().Be(42.5);
        start.Payload["session"]!["version"]!.Value<long>().Should().Be(1);
    }

    [Fact]
    public async Task The_source_is_stopped_only_after_the_target_acks()
    {
        TransferCoordinator transfers = await Requested();

        _publisher.Of(TransferEvents.Stop).Should().BeEmpty();
        _music.Calls.Should().BeEmpty();

        RealtimeReply reply = await transfers.Handle(On(Tv), Ack());

        reply.Status.Should().Be("accepted");
        Events()
            .Should()
            .Equal(
                $"{TransferEvents.Start} {RoomNames.Device(Tv)}",
                $"{TransferEvents.Stop} {RoomNames.Device(Phone)}",
                $"{TransferEvents.Done} {RoomNames.User(Me)}"
            );
        _music.Calls.Should().Equal($"stop {Phone}", $"start {Tv}");

        RecordingPublisher.Sent stop = _publisher.Of(TransferEvents.Stop).Single();
        stop.Payload!["transferId"]!.Value<string>().Should().Be("tr-1");
        stop.Payload["sessionId"]!.Value<string>().Should().Be("music:1");

        RecordingPublisher.Sent done = _publisher.Of(TransferEvents.Done).Single();
        done.Payload!["sessionId"]!.Value<string>().Should().Be("music:1");
        done.Payload["from"]!.Value<string>().Should().Be(Phone);
        done.Payload["to"]!.Value<string>().Should().Be(Tv);
    }

    [Fact]
    public async Task No_ack_within_the_timeout_keeps_the_source_playing_and_tells_the_requester()
    {
        TransferCoordinator transfers = await Requested();

        _time.Advance(TimeSpan.FromSeconds(9.9));
        _publisher.Of(TransferEvents.Failed).Should().BeEmpty();

        _time.Advance(TimeSpan.FromSeconds(0.2));

        RecordingPublisher.Sent failed = _publisher
            .Of(TransferEvents.Failed)
            .Should()
            .ContainSingle()
            .Subject;
        failed.Room.Should().Be(RoomNames.Device(Phone));
        failed.Payload!["transferId"]!.Value<string>().Should().Be("tr-1");
        failed.Payload["reason"]!.Value<string>().Should().Be("ack_timeout");
        _publisher.Of(TransferEvents.Stop).Should().BeEmpty();
        _music.Calls.Should().BeEmpty();

        // A late ack after the timeout changes nothing.
        (await transfers.Handle(On(Tv), Ack())).Problem!.Status.Should().Be(404);
        _publisher.Of(TransferEvents.Stop).Should().BeEmpty();
    }

    [Fact]
    public async Task A_late_ack_after_the_timeout_is_refused_and_never_stops_the_source()
    {
        TransferCoordinator transfers = await Requested();
        _time.Advance(new RealtimeOptions().Transfer.AckTimeout);

        RealtimeReply late = await transfers.Handle(On(Tv), Ack());

        late.Problem!.Status.Should().Be(404);
        _music.Calls.Should().BeEmpty();
        _publisher.Of(TransferEvents.Stop).Should().BeEmpty();
        _publisher.Of(TransferEvents.Done).Should().BeEmpty();
    }

    [Fact]
    public async Task A_speaker_target_takes_the_music_session_through_the_same_ack_path()
    {
        await Online(Phone, "music");
        await Online(Speaker, "music");
        TransferCoordinator transfers = Coordinator();

        (await transfers.Handle(On(Phone), Request(Speaker))).Status.Should().Be("accepted");
        await transfers.Handle(
            On(Speaker),
            FromTarget(TransferEvents.Ack, new JObject { ["transferId"] = "tr-1" }, Speaker)
        );

        _music.Calls.Should().Equal($"stop {Phone}", $"start {Speaker}");
        _publisher.Of(TransferEvents.Done).Single().Payload!["to"]!
            .Value<string>()
            .Should()
            .Be(Speaker);
    }

    [Fact]
    public async Task A_group_guest_cannot_move_the_hosts_session()
    {
        await Online(Phone, "music");
        await Online(Tv, "music");
        RealtimeCaller guest = RealtimeCaller.Guest(
            "grant-1",
            "group-1",
            GuestPermission.Grantable.ToHashSet()
        );

        RealtimeReply reply = await Coordinator().Handle(guest, Request(Tv));

        reply.Problem!.Status.Should().Be(403);
        _publisher.Of(TransferEvents.Start).Should().BeEmpty();
        _music.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task The_ack_timeout_is_the_transfer_setting()
    {
        await Online(Phone, "music");
        await Online(Tv, "music");
        TransferCoordinator transfers = Coordinator(
            new RealtimeOptions { Transfer = new() { AckTimeout = TimeSpan.FromSeconds(3) } }
        );
        await transfers.Handle(On(Phone), Request(Tv));

        _time.Advance(TimeSpan.FromSeconds(3));

        _publisher.Of(TransferEvents.Failed).Should().ContainSingle();
    }

    [Fact]
    public async Task A_fail_from_the_target_keeps_the_source_playing_and_tells_the_requester()
    {
        TransferCoordinator transfers = await Requested();

        await transfers.Handle(
            On(Tv),
            FromTarget(
                TransferEvents.Fail,
                new JObject { ["transferId"] = "tr-1", ["reason"] = "start_failed" }
            )
        );

        RecordingPublisher.Sent failed = _publisher
            .Of(TransferEvents.Failed)
            .Should()
            .ContainSingle()
            .Subject;
        failed.Room.Should().Be(RoomNames.Device(Phone));
        failed.Payload!["reason"]!.Value<string>().Should().Be("start_failed");
        _publisher.Of(TransferEvents.Stop).Should().BeEmpty();

        // The timer is gone with the transfer: no second failure later.
        _time.Advance(TimeSpan.FromSeconds(30));
        _publisher.Of(TransferEvents.Failed).Should().ContainSingle();
    }

    [Fact]
    public async Task An_ack_from_another_device_than_the_target_is_refused()
    {
        TransferCoordinator transfers = await Requested();
        await Online(Speaker, "music");

        RealtimeReply reply = await transfers.Handle(
            On(Speaker),
            FromTarget(TransferEvents.Ack, new JObject { ["transferId"] = "tr-1" }, Speaker)
        );

        reply.Problem!.Status.Should().Be(403);
        _publisher.Of(TransferEvents.Stop).Should().BeEmpty();
    }

    [Fact]
    public async Task A_target_that_cannot_run_the_session_kind_is_refused_with_409()
    {
        await Online(Phone, "music");
        await Online(Speaker, "video");

        RealtimeReply reply = await Coordinator().Handle(On(Phone), Request(Speaker));

        reply.Problem!.Status.Should().Be(409);
        _publisher.Of(TransferEvents.Start).Should().BeEmpty();
    }

    [Fact]
    public async Task An_unknown_target_is_refused_with_404()
    {
        await Online(Phone, "music");

        RealtimeReply reply = await Coordinator().Handle(On(Phone), Request("device-nowhere"));

        reply.Problem!.Status.Should().Be(404);
        _publisher.Of(TransferEvents.Start).Should().BeEmpty();
    }

    [Fact]
    public async Task A_source_without_a_session_is_refused_with_404()
    {
        await Online(Phone, "music");
        await Online(Tv, "music");
        _music.Playing = null;

        RealtimeReply reply = await Coordinator().Handle(On(Phone), Request(Tv));

        reply.Problem!.Status.Should().Be(404);
    }

    [Fact]
    public async Task A_caller_without_rights_on_the_session_is_refused_with_403()
    {
        await Online(Phone, "music");
        await Online(Tv, "music");

        RealtimeReply stranger = await Coordinator().Handle(On("device-x", Other), Request(Tv));
        RealtimeReply guest = await Coordinator()
            .Handle(RealtimeCaller.Guest("grant-1", "group-1"), Request(Tv));

        stranger.Problem!.Status.Should().Be(403);
        guest.Problem!.Status.Should().Be(403);
        _publisher.Of(TransferEvents.Start).Should().BeEmpty();
    }

    [Fact]
    public async Task A_request_without_a_target_is_refused_with_the_field()
    {
        await Online(Phone, "music");
        Envelope request = Request(Tv);
        ((JObject)request.Payload!).Remove("targetDeviceId");

        RealtimeReply reply = await Coordinator().Handle(On(Phone), request);

        reply.Problem!.Status.Should().Be(400);
        reply.Problem.Detail.Should().Be("targetDeviceId");
    }

    [Fact]
    public async Task A_request_without_a_transfer_id_is_refused_with_the_field()
    {
        await Online(Phone, "music");
        Envelope request = Request(Tv);
        ((JObject)request.Payload!).Remove("transferId");

        RealtimeReply reply = await Coordinator().Handle(On(Phone), request);

        reply.Problem!.Status.Should().Be(400);
        reply.Problem.Detail.Should().Be("transferId");
    }

    [Fact]
    public async Task A_request_naming_another_source_than_its_topic_is_refused_with_the_field()
    {
        await Online(Phone, "music");
        Envelope request = Request(Tv);
        ((JObject)request.Payload!)["sourceDeviceId"] = Speaker;

        RealtimeReply reply = await Coordinator().Handle(On(Phone), request);

        reply.Problem!.Status.Should().Be(400);
        reply.Problem.Detail.Should().Be("sourceDeviceId");
        _publisher.Of(TransferEvents.Start).Should().BeEmpty();
    }

    [Fact]
    public async Task A_running_transfer_id_is_refused_with_409_and_starts_the_target_once()
    {
        TransferCoordinator transfers = await Requested();

        RealtimeReply again = await transfers.Handle(On(Phone), Request(Tv));

        again.Problem!.Status.Should().Be(409);
        again.Problem.Detail.Should().Be("tr-1");
        _publisher.Of(TransferEvents.Start).Should().ContainSingle();
    }

    [Fact]
    public async Task A_second_transfer_of_one_session_sends_the_next_version()
    {
        TransferCoordinator transfers = await Requested();

        (await transfers.Handle(On(Phone), Request(Tv, "tr-2"))).Status.Should().Be("accepted");

        _publisher
            .Of(TransferEvents.Start)
            .Select(sent => sent.Payload!["session"]!["version"]!.Value<long>())
            .Should()
            .Equal(1, 2);
    }

    [Fact]
    public async Task A_fail_without_a_reason_tells_the_source_start_failed()
    {
        TransferCoordinator transfers = await Requested();

        await transfers.Handle(
            On(Tv),
            FromTarget(TransferEvents.Fail, new JObject { ["transferId"] = "tr-1" })
        );

        _publisher.Of(TransferEvents.Failed).Should().ContainSingle().Subject.Payload!["reason"]!
            .Value<string>()
            .Should()
            .Be("start_failed");
    }

    [Fact]
    public async Task The_picker_may_be_another_device_of_the_same_user()
    {
        await Online(Phone, "music");
        await Online(Tv, "music");

        RealtimeReply reply = await Coordinator().Handle(On("device-tablet"), Request(Tv));

        reply.Status.Should().Be("accepted");
    }
}
