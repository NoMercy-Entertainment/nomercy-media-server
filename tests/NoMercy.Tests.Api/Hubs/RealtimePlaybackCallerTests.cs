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

using NoMercy.Api.Services.Playback;
using NoMercy.Realtime.Playback;
using NoMercy.Service.Realtime;
using Xunit;

namespace NoMercy.Tests.Api.Hubs;

[Trait("Category", "Unit")]
public class RealtimePlaybackCallerTests
{
    private static PlaybackCall CallWith(
        string? language,
        string country,
        string? bearer,
        string? acceptLanguage = null
    ) =>
        new(
            Guid.NewGuid(),
            "web-1",
            "c-1",
            "StartPlaybackCommand",
            null,
            acceptLanguage,
            language,
            country,
            bearer
        );

    [Fact]
    public void CallerOf_WithABearerAndACountry_CarriesBothToTheCommands()
    {
        PlaybackCall call = CallWith("nl", "NL", "token-1");

        PlaybackCaller caller = RealtimePlaybackCommands.CallerOf(call, "videoHub", "c-9");

        caller.Bearer.Should().Be("token-1");
        caller.Country.Should().Be("NL");
        caller.Language.Should().Be("nl");
    }

    [Fact]
    public void CallerOf_WithTheHubAndConnection_NamesTheHubEndpointAndTheConnection()
    {
        PlaybackCall call = CallWith(null, "US", null, "nl_NL");

        PlaybackCaller caller = RealtimePlaybackCommands.CallerOf(call, "musicHub", "c-9");

        caller.Endpoint.Should().Be("/musicHub");
        caller.ConnectionId.Should().Be("c-9");
        caller.AcceptLanguage.Should().Be("nl_NL");
        caller.UserId.Should().Be(call.OwnerId);
    }
}
