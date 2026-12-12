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
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Newtonsoft.Json.Linq;
using NoMercy.Api.Services.Video;
using NoMercy.Data.Activity;
using NoMercy.Events;
using NoMercy.Networking.Http;
using NoMercy.Realtime.Playback;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;

namespace NoMercy.Tests.Api.Hubs;

[Trait("Category", "Integration")]
public class RealtimeVideoPlaybackTests : IClassFixture<NoMercyApiFactory>
{
    private readonly NoMercyApiFactory _factory;
    private readonly Guid _userId = TestAuthHandler.DefaultUserId;

    public RealtimeVideoPlaybackTests(NoMercyApiFactory factory)
    {
        _factory = factory;
        _factory.CreateClient();
    }

    [Fact]
    public async Task VideoStateRequest_OverRealtime_AnswersWithThePlayerState()
    {
        VideoPlayerStateManager states =
            _factory.Services.GetRequiredService<VideoPlayerStateManager>();
        VideoPlayerState state = new();
        states.UpdateState(_userId, state);

        try
        {
            PlaybackResult result = await Commands()
                .Run(
                    PlaybackKind.Video,
                    new(_userId, null, Guid.NewGuid().ToString(), "GetStateCommand", null)
                );

            result.Status.Should().Be(200);
            result.State.Should().BeSameAs(state);
        }
        finally
        {
            states.RemoveState(_userId);
        }
    }

    [Fact]
    public async Task VideoPlay_OverRealtime_WritesOnePlaybackStartedRow()
    {
        Client device = Registered("/videoHub", $"web-{Guid.NewGuid()}");
        List<ActivityRecordedEvent> rows = [];
        using IDisposable subscription = RecordActivity(rows);

        try
        {
            PlaybackResult result = await Commands()
                .Run(
                    PlaybackKind.Video,
                    new(
                        _userId,
                        device.DeviceId,
                        Guid.NewGuid().ToString(),
                        "StartPlaybackCommand",
                        JObject.FromObject(new { type = "movie", listId = "129", itemId = 129 })
                    )
                );

            result.Status.Should().Be(200);
            rows.Count(row => IsStartedBy(row, device)).Should().Be(1);
        }
        finally
        {
            _factory.Services.GetRequiredService<VideoPlayerStateManager>().RemoveState(_userId);
            Unregister(device);
        }
    }

    [Fact]
    public async Task UnknownVideoRequest_OverRealtime_AnswersNotFound()
    {
        PlaybackResult result = await Commands()
            .Run(
                PlaybackKind.Video,
                new(_userId, null, Guid.NewGuid().ToString(), "NoSuchCommand", null)
            );

        result.Status.Should().Be(404);
    }

    private IPlaybackCommands Commands() =>
        _factory.Services.GetRequiredService<IPlaybackCommands>();

    private IDisposable RecordActivity(List<ActivityRecordedEvent> rows) =>
        _factory
            .Services.GetRequiredService<IEventBus>()
            .Subscribe<ActivityRecordedEvent>(
                (row, _) =>
                {
                    rows.Add(row);
                    return Task.CompletedTask;
                }
            );

    private bool IsStartedBy(ActivityRecordedEvent row, Client device) =>
        row.Type == "playback.started" && row.UserId == _userId && row.DeviceId == device.Id;

    private Client Registered(string endpoint, string deviceId)
    {
        Client client = new()
        {
            Id = Ulid.NewUlid(),
            Sub = _userId,
            DeviceId = deviceId,
            Endpoint = endpoint,
            Type = "web",
            Socket = Mock.Of<ISingleClientProxy>(),
        };
        _factory.GetConnectedClients().Clients[Guid.NewGuid().ToString()] = client;
        return client;
    }

    private void Unregister(Client client)
    {
        KeyValuePair<string, Client> entry = _factory
            .GetConnectedClients()
            .Clients.First(pair => pair.Value == client);
        _factory.GetConnectedClients().Clients.TryRemove(entry.Key, out _);
    }
}
