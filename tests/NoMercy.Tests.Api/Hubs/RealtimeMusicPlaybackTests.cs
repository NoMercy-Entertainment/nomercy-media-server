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
using NoMercy.Api.Services.Music;
using NoMercy.Data.Activity;
using NoMercy.Networking.Http;
using NoMercy.Realtime.Playback;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;

namespace NoMercy.Tests.Api.Hubs;

[Trait("Category", "Integration")]
public class RealtimeMusicPlaybackTests : IClassFixture<NoMercyApiFactory>
{
    private readonly NoMercyApiFactory _factory;
    private readonly PlaybackTestRig _rig;

    public RealtimeMusicPlaybackTests(NoMercyApiFactory factory)
    {
        _factory = factory;
        _factory.CreateClient();
        _rig = new(factory);
    }

    [Fact]
    public async Task MusicStateRequest_OverRealtime_AnswersWithThePlayerState()
    {
        MusicPlayerStateManager states =
            _factory.Services.GetRequiredService<MusicPlayerStateManager>();
        MusicPlayerState state = new();
        states.UpdateState(_rig.UserId, state);

        try
        {
            PlaybackResult result = await _rig.Run(
                PlaybackKind.Music,
                null,
                "GetStateCommand",
                null
            );

            result.Status.Should().Be(200);
            result.State.Should().BeSameAs(state);
        }
        finally
        {
            _rig.EndMusicSession();
        }
    }

    [Fact]
    public async Task MusicPlay_OverRealtime_WritesOnePlaybackStartedRow()
    {
        Client device = _rig.Register("/musicHub", $"web-{Guid.NewGuid()}");
        List<ActivityRecordedEvent> rows = [];
        using IDisposable subscription = _rig.RecordActivity(rows);

        try
        {
            PlaybackResult result = await _rig.Run(
                PlaybackKind.Music,
                device.DeviceId,
                "StartPlaybackCommand",
                JObject.FromObject(
                    new
                    {
                        type = "album",
                        listId = NoMercyApiFactory.AlbumId1,
                        trackId = NoMercyApiFactory.TrackId1,
                    }
                )
            );

            result.Status.Should().Be(200);
            rows.Count(row => _rig.IsStartedBy(row, device)).Should().Be(1);
        }
        finally
        {
            _rig.EndMusicSession();
            _rig.Unregister(device);
        }
    }

    [Fact]
    public async Task MusicPlay_OverRealtimeWithNoOpenMusicHubConnection_AnswersConflict()
    {
        List<ActivityRecordedEvent> rows = [];
        using IDisposable subscription = _rig.RecordActivity(rows);

        PlaybackResult result = await _rig.Run(
            PlaybackKind.Music,
            $"web-{Guid.NewGuid()}",
            "StartPlaybackCommand",
            JObject.FromObject(
                new
                {
                    type = "album",
                    listId = NoMercyApiFactory.AlbumId1,
                    trackId = NoMercyApiFactory.TrackId1,
                }
            )
        );

        result.Status.Should().Be(409);
        rows.Should().BeEmpty();
    }

    [Fact]
    public async Task MusicPlay_FromADeviceOnlyOnRealtime_WritesOnePlaybackStartedRow()
    {
        string deviceId = await _rig.StoreDevice();
        string connectionId = Guid.NewGuid().ToString();
        List<ActivityRecordedEvent> rows = [];
        using IDisposable subscription = _rig.RecordActivity(rows);

        try
        {
            PlaybackResult result = await _rig.RunOn(
                PlaybackKind.Music,
                deviceId,
                connectionId,
                "StartPlaybackCommand",
                JObject.FromObject(
                    new
                    {
                        type = "album",
                        listId = NoMercyApiFactory.AlbumId1,
                        trackId = NoMercyApiFactory.TrackId1,
                    }
                )
            );

            result.Status.Should().Be(200);
            Client device = _factory.GetConnectedClients().Clients[connectionId];
            rows.Count(row => _rig.IsStartedBy(row, device)).Should().Be(1);
        }
        finally
        {
            _rig.EndMusicSession();
            _rig.CloseRealtime(connectionId);
        }
    }

    [Fact]
    public async Task UnknownMusicRequest_OverRealtime_AnswersNotFound()
    {
        PlaybackResult result = await _rig.Run(PlaybackKind.Music, null, "NoSuchCommand", null);

        result.Status.Should().Be(404);
    }
}
