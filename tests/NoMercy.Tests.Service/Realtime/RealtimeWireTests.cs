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

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.Api.EventHandlers;
using NoMercy.Events;
using NoMercy.Events.Music;
using NoMercy.Pages.Dashboard;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Access;
using NoMercy.Realtime;
using NoMercy.Realtime.Features;
using NoMercy.Realtime.Plugins;
using NoMercy.Realtime.Rooms;
using NoMercy.Rune.Engine;
using NoMercy.Service.Realtime;

namespace NoMercy.Tests.Service.Realtime;

[Trait("Category", "Unit")]
public sealed class RealtimeWireTests
{
    private static readonly Guid Owner = Guid.Parse("00000000-0000-4000-8000-000000000001");
    private static readonly Ulid Plugin = Ulid.Parse("01JF0000000000000000000001");

    private readonly List<(string Room, string Event, JToken? Payload)> _sent = [];
    private readonly Mock<IRealtimePublisher> _realtime = new();

    public RealtimeWireTests()
    {
        _realtime
            .Setup(r => r.ToRoom(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<object?>()))
            .Callback((string room, string name, object? data) => Record(room, name, data))
            .Returns(Task.CompletedTask);
        _realtime
            .Setup(r => r.ToUser(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<object?>()))
            .Callback((Guid user, string name, object? data) => Record(RoomNames.User(user), name, data))
            .Returns(Task.CompletedTask);
        _realtime
            .Setup(r => r.ToEveryone(It.IsAny<string>(), It.IsAny<object?>()))
            .Callback((string name, object? data) => Record(RoomNames.Server, name, data))
            .Returns(Task.CompletedTask);
    }

    private static readonly JsonSerializer Wire = JsonSerializer.Create(RuneJson.Settings);

    private void Record(string room, string name, object? data) =>
        _sent.Add((room, name, data switch
        {
            null => null,
            _ => JToken.FromObject(data, Wire),
        }));

    [Fact]
    public async Task AJobStartOrEnd_SendsARuneChangeNamingQueueJobToTheServerRoom()
    {
        await new JobsListChange(new RuneChangeRealtime(_realtime.Object)).JobListChanged();

        (string room, string name, JToken? payload) = _sent.Should().ContainSingle().Subject;
        room.Should().Be(RoomNames.Server);
        name.Should().Be(RuneChangeRealtime.Event);
        payload!["changed"]!.Values<string>().Should().Equal("QueueJob");
    }

    [Fact]
    public async Task APlaylistChange_SendsARuneChangeNamingPlaylistToItsOwnersRoom()
    {
        InMemoryEventBus bus = new();
        using MusicPlaylistChange handler = new(bus, new RuneChangeRealtime(_realtime.Object));

        await bus.PublishAsync(
            new MusicPlaylistChangedEvent { UserId = Owner, PlaylistId = Guid.NewGuid() }
        );

        (string room, string name, JToken? payload) = _sent.Should().ContainSingle().Subject;
        room.Should().Be(RoomNames.User(Owner));
        name.Should().Be(RuneChangeRealtime.Event);
        payload!["changed"]!.Values<string>().Should().Equal("Playlist");
    }

    [Fact]
    public async Task APluginPush_GoesToTheOldHubAndToThePluginEventsRoom()
    {
        Mock<IPluginHubContext> old = new();
        RealtimePluginHubContext context = new(old.Object, Plugin, _realtime.Object);

        await context.PushAsync("tick", new { n = 1 });

        old.Verify(o => o.PushAsync("tick", It.IsAny<object?>()), Times.Once);
        (string room, string name, JToken? payload) = _sent.Should().ContainSingle().Subject;
        room.Should().Be(RoomNames.PluginEvents(Plugin.ToString()));
        name.Should().Be(PluginEvents.Message);
        payload!["type"]!.Value<string>().Should().Be("tick");
        payload["payload"]!["n"]!.Value<int>().Should().Be(1);
    }

    [Fact]
    public async Task APluginPushToOneUser_GoesToThatUsersRoom()
    {
        Mock<IPluginHubContext> old = new();
        RealtimePluginHubContext context = new(old.Object, Plugin, _realtime.Object);

        await context.PushToUserAsync(Owner.ToString(), "tick", null);

        old.Verify(o => o.PushToUserAsync(Owner.ToString(), "tick", null), Times.Once);
        _sent.Should().ContainSingle().Which.Room.Should().Be(RoomNames.User(Owner));
    }

    [Fact]
    public void APluginAccessAnswer_GoesToTheOldHubAndToTheUsersRoomWithTheOldFields()
    {
        Mock<IPluginAccessHub> old = new(MockBehavior.Strict);
        old.Setup(o => o.Send(Owner, Plugin, "member"));
        PluginAccessRealtime sender = new(old.Object, _realtime.Object);

        sender.Send(Owner, Plugin, "member");

        old.Verify(o => o.Send(Owner, Plugin, "member"), Times.Once);
        (string room, string name, JToken? payload) = _sent.Should().ContainSingle().Subject;
        room.Should().Be(RoomNames.User(Owner));
        name.Should().Be("PluginAccessChanged");
        payload!["pluginId"]!.Value<string>().Should().Be(Plugin.ToString());
        payload["access"]!.Value<string>().Should().Be("member");
    }
}
