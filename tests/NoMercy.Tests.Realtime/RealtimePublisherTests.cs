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

using System.Text.Json.Nodes;
using Microsoft.AspNetCore.SignalR;
using Moq;
using NoMercy.Realtime;
using NoMercy.Realtime.Resync;
using NoMercy.Realtime.Rooms;
using Xunit;

namespace NoMercy.Tests.Realtime;

[Trait("Category", "Unit")]
public sealed class RealtimePublisherTests
{
    private static readonly Guid Me = Guid.Parse("00000000-0000-4000-8000-000000000001");

    private readonly Mock<IClientProxy> _room = new();
    private readonly Mock<IHubClients> _clients = new();
    private readonly RealtimePublisher _publisher;

    public RealtimePublisherTests()
    {
        _clients.Setup(clients => clients.Group(RoomNames.User(Me))).Returns(_room.Object);
        Mock<IHubContext<RealtimeHub>> hub = new();
        hub.SetupGet(context => context.Clients).Returns(_clients.Object);
        _publisher = new(hub.Object, new VersionStore(new RealtimeOptions()));
    }

    private string? Sent()
    {
        IInvocation? send = _room.Invocations.SingleOrDefault(call =>
            call.Method.Name == nameof(IClientProxy.SendCoreAsync)
        );

        send?.Arguments[0].Should().Be(RealtimeHub.Message);

        return send switch
        {
            null => null,
            _ => ((object?[])send.Arguments[1])[0] as string,
        };
    }

    [Fact]
    public async Task A_message_to_a_user_goes_to_that_users_room_as_one_envelope_with_its_version()
    {
        await _publisher.ToUser(Me, "RuneChange", new { changed = new[] { "MusicLike" } });

        Sent()
            .Should()
            .Be(
                $"{{\"topic\":\"{RoomNames.User(Me)}\",\"event\":\"RuneChange\",\"payload\":{{\"changed\":[\"MusicLike\"]}},\"version\":1}}"
            );
    }

    [Fact]
    public async Task A_json_object_inside_a_payload_is_sent_as_its_own_json()
    {
        JsonNode? data = JsonNode.Parse("{\"n\":1,\"list\":[1,2]}");

        await _publisher.ToUser(Me, "PluginMessage", new { type = "tick", payload = data });

        Sent()
            .Should()
            .Be(
                $"{{\"topic\":\"{RoomNames.User(Me)}\",\"event\":\"PluginMessage\",\"payload\":{{\"type\":\"tick\",\"payload\":{{\"n\":1,\"list\":[1,2]}}}},\"version\":1}}"
            );
    }

    [Fact]
    public async Task A_json_value_as_the_whole_payload_is_sent_as_its_own_json()
    {
        await _publisher.ToUser(Me, "PluginMessage", JsonValue.Create("hello"));

        Sent()
            .Should()
            .Be(
                $"{{\"topic\":\"{RoomNames.User(Me)}\",\"event\":\"PluginMessage\",\"payload\":\"hello\",\"version\":1}}"
            );
    }

    [Fact]
    public async Task A_second_message_to_the_same_room_has_the_next_version()
    {
        await _publisher.ToUser(Me, "RuneChange", new { });
        _room.Invocations.Clear();

        await _publisher.ToUser(Me, "RuneChange", new { });

        Sent().Should().EndWith("\"version\":2}");
    }
}
