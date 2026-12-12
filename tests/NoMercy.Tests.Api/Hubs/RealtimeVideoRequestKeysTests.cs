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
using NoMercy.Networking.Http;
using NoMercy.Realtime.Playback;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;

namespace NoMercy.Tests.Api.Hubs;

[Trait("Category", "Integration")]
public class RealtimeVideoRequestKeysTests : IClassFixture<NoMercyApiFactory>
{
    private readonly PlaybackTestRig _rig;

    public RealtimeVideoRequestKeysTests(NoMercyApiFactory factory)
    {
        factory.CreateClient();
        _rig = new(factory);
    }

    [Fact]
    public async Task PlaybackCommand_WithADataKey_PassesTheValueToTheCommand()
    {
        PlaybackResult result = await _rig.Run(
            PlaybackKind.Video,
            null,
            "PlaybackCommand",
            JObject.FromObject(new { command = "volume", data = 50 })
        );

        result.Status.Should().Be(200);
    }

    [Fact]
    public async Task PlaybackCommand_WithNoDataKey_AnswersInvalidInput()
    {
        PlaybackResult result = await _rig.Run(
            PlaybackKind.Video,
            null,
            "PlaybackCommand",
            JObject.FromObject(new { command = "volume" })
        );

        result.Status.Should().Be(400);
    }

    [Fact]
    public async Task ChangeDeviceCommand_WithNoDeviceIdKey_AnswersInvalidInput()
    {
        PlaybackResult result = await _rig.Run(
            PlaybackKind.Video,
            null,
            "ChangeDeviceCommand",
            JObject.FromObject(new { })
        );

        result.Status.Should().Be(400);
    }

    [Fact]
    public async Task ChangeDeviceCommand_WithADeviceIdKey_ReachesTheCommandBeyondItsInputCheck()
    {
        PlaybackResult result = await _rig.Run(
            PlaybackKind.Video,
            null,
            "ChangeDeviceCommand",
            JObject.FromObject(new { deviceId = $"web-{Guid.NewGuid()}" })
        );

        result.Status.Should().NotBe(400);
    }

    [Fact]
    public async Task StartPlaybackCommand_WithNoListIdKey_AnswersInvalidInput()
    {
        PlaybackResult result = await RunStart(new { type = "movie" });

        result.Status.Should().Be(400);
    }

    [Fact]
    public async Task StartPlaybackCommand_WithAnItemIdKeyOfZero_AnswersInvalidInput()
    {
        PlaybackResult result = await RunStart(
            new
            {
                type = "movie",
                listId = "129",
                itemId = 0,
            }
        );

        result.Status.Should().Be(400);
    }

    private async Task<PlaybackResult> RunStart(object payload)
    {
        Client device = _rig.Register("/videoHub", $"web-{Guid.NewGuid()}");

        try
        {
            return await _rig.Run(
                PlaybackKind.Video,
                device.DeviceId,
                "StartPlaybackCommand",
                JObject.FromObject(payload)
            );
        }
        finally
        {
            _rig.Unregister(device);
        }
    }
}
