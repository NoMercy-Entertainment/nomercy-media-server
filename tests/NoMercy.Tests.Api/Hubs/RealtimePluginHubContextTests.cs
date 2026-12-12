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

using Moq;
using Newtonsoft.Json.Linq;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.Realtime;
using NoMercy.Realtime.Plugins;
using NoMercy.Realtime.Rooms;
using NoMercy.Service.Realtime;
using Xunit;

namespace NoMercy.Tests.Api.Hubs;

[Trait("Category", "Unit")]
public class RealtimePluginHubContextTests
{
    private static readonly Ulid Plugin = Ulid.NewUlid();

    private readonly Mock<IPluginHubContext> _old = new();
    private readonly Mock<IRealtimePublisher> _publisher = new();
    private readonly RealtimePluginHubContext _context;
    private object? _sent;

    public RealtimePluginHubContextTests()
    {
        _publisher
            .Setup(p => p.ToRoom(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<object?>()))
            .Callback<string, string, object?>((_, _, payload) => _sent = payload)
            .Returns(Task.CompletedTask);
        _publisher
            .Setup(p => p.ToUser(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<object?>()))
            .Callback<Guid, string, object?>((_, _, payload) => _sent = payload)
            .Returns(Task.CompletedTask);
        _context = new(_old.Object, Plugin, _publisher.Object);
    }

    [Fact]
    public async Task PushAsync_Always_ReachesTheOldHubGroupAndThePluginRoomOnce()
    {
        await _context.PushAsync("tick", new { n = 1 });

        _old.Verify(o => o.PushAsync("tick", It.IsAny<object?>()), Times.Once);
        _publisher.Verify(
            p =>
                p.ToRoom(
                    RoomNames.PluginEvents(Plugin.ToString()),
                    PluginEvents.Message,
                    It.IsAny<object?>()
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task PushAsync_ToTheRoom_CarriesTheSameFieldsAsTheOldPluginHub()
    {
        await _context.PushAsync("tick", new { n = 1 });

        JObject message = JObject.FromObject(_sent!);
        message.Properties().Select(p => p.Name).Should().Equal("pluginId", "type", "payload");
        message["type"]!.Value<string>().Should().Be("tick");
        message["payload"]!["n"]!.Value<int>().Should().Be(1);
    }

    [Fact]
    public async Task PushToUserAsync_WithAUserId_ReachesTheOldHubAndThatUsersRoom()
    {
        Guid user = Guid.NewGuid();

        await _context.PushToUserAsync(user.ToString(), "tick", new { n = 1 });

        _old.Verify(
            o => o.PushToUserAsync(user.ToString(), "tick", It.IsAny<object?>()),
            Times.Once
        );
        _publisher.Verify(
            p => p.ToUser(user, PluginEvents.Message, It.IsAny<object?>()),
            Times.Once
        );
    }

    [Fact]
    public async Task PushToUserAsync_WithAnIdThatIsNoGuid_ReachesOnlyTheOldHub()
    {
        await _context.PushToUserAsync("not-a-guid", "tick", null);

        _old.Verify(o => o.PushToUserAsync("not-a-guid", "tick", null), Times.Once);
        _publisher.Verify(
            p => p.ToUser(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<object?>()),
            Times.Never
        );
    }
}
