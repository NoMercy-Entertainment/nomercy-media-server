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
using NoMercy.Api.Hubs;
using NoMercy.Data.Activity;
using NoMercy.Networking.Http;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;

namespace NoMercy.Tests.Api;

[Trait("Category", "Integration")]
public class MusicHubPlaybackTests : IClassFixture<NoMercyApiFactory>
{
    private readonly NoMercyApiFactory _factory;
    private readonly PlaybackTestRig _rig;

    public MusicHubPlaybackTests(NoMercyApiFactory factory)
    {
        _factory = factory;
        _factory.CreateClient();
        _rig = new(factory);
    }

    [Fact]
    public async Task StartPlaybackCommand_OverTheHub_WritesOnePlaybackStartedRow()
    {
        Client device = _rig.Register("/musicHub", $"web-{Guid.NewGuid()}");
        List<ActivityRecordedEvent> rows = [];
        using IDisposable subscription = _rig.RecordActivity(rows);
        using IServiceScope scope = _factory.Services.CreateScope();
        MusicHub hub = scope.ServiceProvider.GetRequiredService<MusicHub>();
        hub.Context = _rig.CallerContext(_rig.ConnectionOf(device));

        try
        {
            HubCommandResult result = await hub.StartPlaybackCommand(
                "album",
                NoMercyApiFactory.AlbumId1,
                NoMercyApiFactory.TrackId1
            );

            result.Ok.Should().BeTrue();
            rows.Count(row => _rig.IsStartedBy(row, device)).Should().Be(1);
        }
        finally
        {
            _rig.EndMusicSession();
            _rig.Unregister(device);
        }
    }

    [Fact]
    public async Task StartPlaybackCommand_Favorites_StartsALikedTrackOfTheCaller()
    {
        Client device = _rig.Register("/musicHub", $"web-{Guid.NewGuid()}");
        List<ActivityRecordedEvent> rows = [];
        using IDisposable subscription = _rig.RecordActivity(rows);
        using IServiceScope scope = _factory.Services.CreateScope();
        MusicHub hub = scope.ServiceProvider.GetRequiredService<MusicHub>();
        hub.Context = _rig.CallerContext(_rig.ConnectionOf(device));

        try
        {
            HubCommandResult result = await hub.StartPlaybackCommand(
                "favorites",
                TestAuthHandler.DefaultUserId,
                NoMercyApiFactory.TrackId1
            );

            result.Ok.Should().BeTrue();
            rows.Count(row => _rig.IsStartedBy(row, device)).Should().Be(1);
        }
        finally
        {
            _rig.EndMusicSession();
            _rig.Unregister(device);
        }
    }
}
