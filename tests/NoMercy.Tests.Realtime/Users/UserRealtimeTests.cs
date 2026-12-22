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
using Moq;
using Newtonsoft.Json.Linq;
using NoMercy.Realtime;
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Devices;
using NoMercy.Realtime.Resync;
using NoMercy.Realtime.Rooms;
using NoMercy.Realtime.Users;
using NoMercy.Rune.Engine;
using NoMercy.Rune.Realtime;
using NoMercy.Tests.Realtime.Fakes;
using Xunit;

namespace NoMercy.Tests.Realtime.Users;

[Trait("Category", "Unit")]
public sealed class UserRealtimeTests
{
    private static readonly Guid Me = Guid.Parse("00000000-0000-4000-8000-000000000001");
    private static readonly Guid Other = Guid.Parse("00000000-0000-4000-8000-000000000002");
    private const string Sender = "connection-1";

    private sealed class FixedCallers(RealtimeCaller caller) : IRealtimeCallers
    {
        public RealtimeCaller? Of(HubCallerContext context) => caller;
    }

    private readonly Mock<IHubClients> _clients = new();
    private readonly Mock<IClientProxy> _others = new();
    private readonly Mock<HubCallerContext> _context = new();
    private RealtimeOptions _options = new();
    private VersionStore _versions;
    private UserRealtime _feature;

    public UserRealtimeTests()
    {
        _clients
            .Setup(clients =>
                clients.GroupExcept(It.IsAny<string>(), It.IsAny<IReadOnlyList<string>>())
            )
            .Returns(_others.Object);
        _clients
            .Setup(clients => clients.Group(It.IsAny<string>()))
            .Returns(new Mock<IClientProxy>().Object);
        _context.SetupGet(context => context.ConnectionId).Returns(Sender);
        (_versions, _feature) = Build(_options);
    }

    private (VersionStore, UserRealtime) Build(RealtimeOptions options)
    {
        _options = options;
        Mock<IHubContext<RealtimeHub>> hub = new();
        hub.SetupGet(context => context.Clients).Returns(_clients.Object);
        VersionStore versions = VersionStores.CountingFromOne(options);
        return (
            versions,
            new UserRealtime(
                new RealtimePublisher(hub.Object, versions),
                new SyncedSettings(),
                options
            )
        );
    }

    private RealtimeHub Hub() =>
        new(
            new FixedCallers(Member(Me)),
            new RoomRights([]),
            _versions,
            new RealtimeConnections(),
            Registry(new FakeDeviceStore()),
            [_feature]
        )
        {
            Context = _context.Object,
            Groups = new Mock<IGroupManager>().Object,
        };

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
                NullLogger<DeviceUplink>.Instance
            ),
            NullLogger<DeviceRegistry>.Instance
        );

    private static RealtimeCaller Member(Guid id) =>
        RealtimeCaller.Member(id, "device-1", TestRoles.Viewer);

    private static Envelope Change(Guid owner, string name, JToken value) =>
        new()
        {
            Topic = RoomNames.User(owner),
            Event = UserEvents.SettingChanged,
            Payload = new JObject { ["name"] = name, ["value"] = value },
        };

    private Task<RealtimeReply> Set(string name, JToken value) =>
        _feature.Handle(Member(Me), Sender, Change(Me, name, value));

    private List<string> SentToOthers() =>
        _others
            .Invocations.Where(call => call.Method.Name == nameof(IClientProxy.SendCoreAsync))
            .Select(call => (string)((object?[])call.Arguments[1])[0]!)
            .ToList();

    [Fact]
    public async Task A_user_cannot_send_a_setting_to_another_users_room()
    {
        string reply = await Hub().Send(RuneJson.Write(Change(Other, "colorScheme", "dark")));

        reply.Should().Contain("\"status\":\"refused\"").And.Contain("403");
        _others.Invocations.Should().BeEmpty();
    }

    [Fact]
    public async Task The_feature_itself_refuses_a_setting_for_another_users_room()
    {
        RealtimeReply reply = await _feature.Handle(
            Member(Me),
            Sender,
            Change(Other, "colorScheme", "dark")
        );

        reply.Problem!.Status.Should().Be(403);
        _others.Invocations.Should().BeEmpty();
    }

    [Fact]
    public async Task A_changed_setting_reaches_the_users_other_connections_and_not_the_sender()
    {
        RealtimeReply reply = await Set("colorScheme", "light");

        reply.Status.Should().Be("accepted");
        _clients.Verify(
            clients =>
                clients.GroupExcept(
                    RoomNames.User(Me),
                    It.Is<IReadOnlyList<string>>(ids => ids.SequenceEqual(new[] { Sender }))
                ),
            Times.Once
        );
        _clients.Verify(clients => clients.Group(It.IsAny<string>()), Times.Never);
        SentToOthers()
            .Should()
            .Equal(
                $"{{\"topic\":\"{RoomNames.User(Me)}\",\"event\":\"setting.changed\",\"payload\":{{\"name\":\"colorScheme\",\"value\":\"light\"}},\"version\":1}}"
            );
    }

    [Fact]
    public async Task A_sent_through_the_hub_setting_is_echoed_without_the_sending_connection()
    {
        string reply = await Hub().Send(RuneJson.Write(Change(Me, "videoSeekStep", 15)));

        reply.Should().Be("{\"status\":\"accepted\"}");
        _clients.Verify(
            clients =>
                clients.GroupExcept(
                    RoomNames.User(Me),
                    It.Is<IReadOnlyList<string>>(ids => ids.SequenceEqual(new[] { Sender }))
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task The_value_is_passed_on_raw()
    {
        await Set("crossfadeDuration", 0.3);
        await Set("autoSkipChapters", true);

        SentToOthers()[0].Should().Contain("\"value\":0.3");
        SentToOthers()[1].Should().Contain("\"value\":true");
    }

    [Fact]
    public async Task A_name_outside_the_synced_list_is_refused_and_sent_to_no_one()
    {
        RealtimeReply reply = await Set("rune.query.staleMs", 5);

        reply.Problem!.Status.Should().Be(400);
        reply.Problem.Detail.Should().Be("name");
        _others.Invocations.Should().BeEmpty();
    }

    [Fact]
    public async Task The_synced_list_is_a_setting_a_new_name_there_is_accepted()
    {
        (_versions, _feature) = Build(
            new()
            {
                UserSettings = new() { SyncedNames = new HashSet<string> { "rune.query.staleMs" } },
            }
        );

        RealtimeReply custom = await Set("rune.query.staleMs", 5);
        RealtimeReply builtIn = await Set("colorScheme", "dark");

        custom.Status.Should().Be("accepted");
        builtIn.Problem!.Status.Should().Be(400);
    }

    [Fact]
    public async Task A_value_that_is_not_a_plain_string_number_or_boolean_is_refused()
    {
        RealtimeReply list = await Set("colorScheme", new JArray("dark"));
        RealtimeReply nothing = await Set("colorScheme", JValue.CreateNull());

        list.Problem!.Detail.Should().Be("value");
        nothing.Problem!.Detail.Should().Be("value");
        _others.Invocations.Should().BeEmpty();
    }

    [Fact]
    public async Task A_text_longer_than_the_named_limit_is_refused()
    {
        (_versions, _feature) = Build(new() { UserSettings = new() { MaxTextLength = 4 } });

        RealtimeReply fits = await Set("colorScheme", "dark");
        RealtimeReply tooLong = await Set("colorScheme", "light");

        fits.Status.Should().Be("accepted");
        tooLong.Problem!.Detail.Should().Be("value");
    }

    [Fact]
    public async Task An_unknown_user_room_event_is_refused()
    {
        RealtimeReply reply = await _feature.Handle(
            Member(Me),
            Sender,
            new Envelope { Topic = RoomNames.User(Me), Event = "user.nope" }
        );

        reply.Problem!.Status.Should().Be(404);
    }

    [Fact]
    public async Task A_reconnecting_client_gets_the_settings_changed_since_its_last_version()
    {
        await Set("colorScheme", "light");
        await Set("videoSeekStep", 30);

        string missed = await Hub()
            .Resync(RuneJson.Write(new Dictionary<string, long> { [RoomNames.User(Me)] = 1 }));

        missed
            .Should()
            .Contain("\"name\":\"videoSeekStep\",\"value\":30},\"version\":2")
            .And.NotContain("colorScheme");
    }

    [Fact]
    public async Task A_client_that_missed_more_than_the_room_history_still_gets_the_latest_value_of_each_changed_setting()
    {
        (_versions, _feature) = Build(new() { HistoryPerRoom = 1 });
        await Set("colorScheme", "light");
        await Set("videoSeekStep", 30);
        await Set("colorScheme", "dark");
        _versions.Stamp(new() { Topic = RoomNames.User(Me), Event = "RuneChange" });

        string missed = await Hub()
            .Resync(RuneJson.Write(new Dictionary<string, long> { [RoomNames.User(Me)] = 1 }));

        JObject room = (JObject)JArray.Parse(missed).Single();
        room["reload"]!.Value<bool>().Should().BeTrue();
        room["envelopes"]!
            .Select(envelope =>
                $"{envelope["payload"]!["name"]}={envelope["payload"]!["value"]}@{envelope["version"]}"
            )
            .Should()
            .Equal("videoSeekStep=30@2", "colorScheme=dark@3");
    }

    [Fact]
    public async Task A_resync_never_hands_out_another_users_settings()
    {
        await Set("colorScheme", "light");

        IReadOnlyList<Envelope> theirs = _feature.CatchUp(Member(Other), RoomNames.User(Me), 0);

        theirs.Should().BeEmpty();
    }
}
