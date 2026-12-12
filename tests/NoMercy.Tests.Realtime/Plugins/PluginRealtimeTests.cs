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
using NoMercy.Realtime.Plugins;
using NoMercy.Realtime.Rooms;
using NoMercy.Rune.Realtime;
using Xunit;

namespace NoMercy.Tests.Realtime.Plugins;

[Trait("Category", "Unit")]
public sealed class PluginRealtimeTests
{
    private static readonly Guid Me = Guid.Parse("00000000-0000-4000-8000-000000000001");
    private static readonly Guid Other = Guid.Parse("00000000-0000-4000-8000-000000000002");
    private const string PluginId = "plugin-1";

    private sealed class Installed(params Guid[] allowed) : IRoomAccess
    {
        public string Kind => RoomNames.PluginKind;

        public bool CanJoin(RealtimeCaller caller, string id) =>
            id.StartsWith($"{PluginId}:") && allowed.Contains(caller.UserId!.Value);
    }

    private sealed class Requests : IPluginRequests
    {
        public List<(string Method, JToken? Payload)> Sent { get; } = [];

        public Task<bool> Send(
            RealtimeCaller caller,
            string connectionId,
            string topic,
            string pluginId,
            string method,
            JToken? payload,
            CancellationToken ct = default
        )
        {
            Sent.Add((method, payload));
            return Task.FromResult(true);
        }
    }

    private readonly Requests _requests = new();
    private readonly RoomRights _rights = new([], [new Installed(Me)]);

    private static RealtimeCaller Member(Guid id) =>
        RealtimeCaller.Member(id, "device-1", TestRoles.Viewer);

    private static Envelope Send(string method) =>
        new()
        {
            Topic = RoomNames.PluginEvents(PluginId),
            Event = PluginEvents.Send,
            Payload = new JObject
            {
                ["method"] = method,
                ["payload"] = new JObject { ["n"] = 1 },
            },
        };

    [Fact]
    public async Task A_user_with_access_reaches_the_plugin_and_a_user_without_does_not()
    {
        PluginRealtime feature = new(_requests, _rights);

        RealtimeReply allowed = await feature.Handle(Member(Me), "c-1", Send("ping"));
        RealtimeReply refused = await feature.Handle(Member(Other), "c-2", Send("ping"));

        allowed.Status.Should().Be("accepted");
        refused.Status.Should().Be("refused");
        _requests.Sent.Should().ContainSingle().Which.Method.Should().Be("ping");
    }

    [Fact]
    public void The_events_room_of_a_plugin_follows_the_hosts_access_for_installed_plugins()
    {
        string room = RoomNames.PluginEvents(PluginId);

        _rights.CanJoin(Member(Me), room).Should().BeTrue();
        _rights.CanJoin(Member(Other), room).Should().BeFalse();
        _rights.CanJoin(Member(Me), RoomNames.PluginEvents("plugin-2")).Should().BeFalse();
    }

    [Theory]
    [InlineData("array")]
    [InlineData("string")]
    [InlineData("number")]
    public async Task A_message_whose_payload_is_not_an_object_is_refused_with_a_400(string kind)
    {
        PluginRealtime feature = new(_requests, _rights);
        JToken payload = kind switch
        {
            "array" => new JArray("ping"),
            "string" => new JValue("ping"),
            _ => new JValue(5),
        };

        RealtimeReply reply = await feature.Handle(
            Member(Me),
            "c-1",
            Send("ping") with
            {
                Payload = payload,
            }
        );

        reply.Problem!.Status.Should().Be(400);
        _requests.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task A_message_without_a_method_or_with_an_unknown_event_is_refused()
    {
        PluginRealtime feature = new(_requests, _rights);
        Envelope noMethod = Send("") with { Payload = new JObject() };
        Envelope unknown = Send("ping") with { Event = "plugin.other" };

        (await feature.Handle(Member(Me), "c-1", noMethod)).Status.Should().Be("refused");
        (await feature.Handle(Member(Me), "c-1", unknown)).Status.Should().Be("refused");
        _requests.Sent.Should().BeEmpty();
    }
}
