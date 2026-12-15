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

using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json.Linq;
using NoMercy.Api.Services.Video;
using NoMercy.Data.Activity;
using NoMercy.Networking.Http;
using NoMercy.Realtime.Playback;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;

namespace NoMercy.Tests.Api.Hubs;

[Trait("Category", "Integration")]
public class RealtimeVideoPlaybackTests : IClassFixture<NoMercyApiFactory>
{
    private readonly NoMercyApiFactory _factory;
    private readonly PlaybackTestRig _rig;

    public RealtimeVideoPlaybackTests(NoMercyApiFactory factory)
    {
        _factory = factory;
        _factory.CreateClient();
        _rig = new(factory);
    }

    [Fact]
    public async Task VideoStateRequest_OverRealtime_AnswersWithThePlayerState()
    {
        VideoPlayerStateManager states =
            _factory.Services.GetRequiredService<VideoPlayerStateManager>();
        VideoPlayerState state = new();
        states.UpdateState(_rig.UserId, state);

        try
        {
            PlaybackResult result = await _rig.Run(
                PlaybackKind.Video,
                null,
                "GetStateCommand",
                null
            );

            result.Status.Should().Be(200);
            result.State.Should().BeSameAs(state);
        }
        finally
        {
            states.RemoveState(_rig.UserId);
        }
    }

    [Fact]
    public async Task VideoPlay_OverRealtime_WritesOnePlaybackStartedRow()
    {
        Client device = _rig.Register("/videoHub", $"web-{Guid.NewGuid()}");
        List<ActivityRecordedEvent> rows = [];
        using IDisposable subscription = _rig.RecordActivity(rows);

        try
        {
            PlaybackResult result = await _rig.Run(
                PlaybackKind.Video,
                device.DeviceId,
                "StartPlaybackCommand",
                JObject.FromObject(
                    new
                    {
                        type = "movie",
                        listId = "129",
                        itemId = 129,
                    }
                )
            );

            result.Status.Should().Be(200);
            rows.Count(row => _rig.IsStartedBy(row, device)).Should().Be(1);
        }
        finally
        {
            _factory
                .Services.GetRequiredService<VideoPlayerStateManager>()
                .RemoveState(_rig.UserId);
            _rig.Unregister(device);
        }
    }

    [Fact]
    public async Task VideoPlay_OverRealtimeWithNoOpenVideoHubConnection_AnswersConflict()
    {
        try
        {
            PlaybackResult result = await _rig.Run(
                PlaybackKind.Video,
                $"web-{Guid.NewGuid()}",
                "StartPlaybackCommand",
                JObject.FromObject(
                    new
                    {
                        type = "movie",
                        listId = "129",
                        itemId = 129,
                    }
                )
            );

            result.Status.Should().Be(409);
        }
        finally
        {
            _factory
                .Services.GetRequiredService<VideoPlayerStateManager>()
                .RemoveState(_rig.UserId);
        }
    }

    [Fact]
    public async Task VideoPlay_FromADeviceOnlyOnRealtime_WritesOnePlaybackStartedRow()
    {
        string deviceId = await _rig.StoreDevice();
        string connectionId = Guid.NewGuid().ToString();
        List<ActivityRecordedEvent> rows = [];
        using IDisposable subscription = _rig.RecordActivity(rows);

        try
        {
            PlaybackResult result = await _rig.RunOn(
                PlaybackKind.Video,
                deviceId,
                connectionId,
                "StartPlaybackCommand",
                JObject.FromObject(
                    new
                    {
                        type = "movie",
                        listId = "129",
                        itemId = 129,
                    }
                )
            );

            result.Status.Should().Be(200);
            Client device = _factory.GetConnectedClients().Clients[connectionId];
            rows.Count(row => _rig.IsStartedBy(row, device)).Should().Be(1);
        }
        finally
        {
            _factory
                .Services.GetRequiredService<VideoPlayerStateManager>()
                .RemoveState(_rig.UserId);
            _rig.CloseRealtime(connectionId);
        }
    }

    [Fact]
    public async Task UnknownVideoRequest_OverRealtime_AnswersNotFound()
    {
        PlaybackResult result = await _rig.Run(PlaybackKind.Video, null, "NoSuchCommand", null);

        result.Status.Should().Be(404);
    }
}
