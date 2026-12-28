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

using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json.Linq;
using NoMercy.Api.Services;
using NoMercy.Encoder.Codecs;
using NoMercy.Encoder.LiveTranscode;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;

namespace NoMercy.Tests.Api.Streaming;

/// <summary>A user with two live sessions, the most one user may have, chooses a target for a third player.</summary>
[Trait("Category", "Streaming")]
public sealed class SessionLimitWithChoiceTests : IClassFixture<NoMercyApiFactory>, IDisposable
{
    private readonly CapturingLogger<LiveTranscodeService> _log = new();
    private readonly LiveStartHost _host;

    public SessionLimitWithChoiceTests(NoMercyApiFactory factory) =>
        _host = new(
            factory,
            LiveStartHost.MakeSource("h264", 8, "bt709"),
            services => services.AddSingleton<ILogger<LiveTranscodeService>>(_log)
        );

    public void Dispose() => _host.Dispose();

    [Fact]
    public async Task NobodyWatches_TheSessionThatAskedForAPieceLongestAgoEnds()
    {
        (string first, string second) = await StartTwoAsync();
        await ReadPieceAsync(first);

        await _host.StartChoiceAsync(await _host.MakeChoiceAsync());

        _host.IsLive(first).Should().BeTrue();
        _host.IsLive(second).Should().BeFalse();
    }

    [Fact]
    public async Task OneIsWatched_TheOtherEnds()
    {
        (string first, string second) = await StartTwoAsync();
        Watch(first);

        await _host.StartChoiceAsync(await _host.MakeChoiceAsync());

        _host.IsLive(first).Should().BeTrue();
        _host.IsLive(second).Should().BeFalse();
    }

    [Fact]
    public async Task WatchersThatAskForNoPieces_DoNotKeepASession()
    {
        (string first, string second) = await StartTwoAsync();
        Watch(first, second);
        _host.Limits.WatchedPieceSeconds = 0;

        await _host.StartChoiceAsync(await _host.MakeChoiceAsync());

        _host.IsLive(first).Should().BeFalse();
        _host.IsLive(second).Should().BeTrue();
    }

    [Fact]
    public async Task BothAreWatched_TheServerIsBusyAndAllSessionsStay()
    {
        (string first, string second) = await StartTwoAsync();
        Watch(first, second);
        string foreign = RegisterSessionOfOtherUser();

        JObject problem = await StartWithChoiceTests.ReadRefusalAsync(
            _host,
            await _host.MakeChoiceAsync(),
            HttpStatusCode.ServiceUnavailable
        );

        problem.Value<string>("code").Should().Be("server_busy");
        new[] { first, second, foreign }.Should().OnlyContain(session => _host.IsLive(session));
    }

    [Fact]
    public async Task ReplacedSession_EndsFirstEvenWhenItIsWatched()
    {
        (string first, string second) = await StartTwoAsync();
        Watch(first, second);
        JObject choice = await _host.MakeChoiceAsync();
        choice["replaces_session_id"] = second;

        await _host.StartChoiceAsync(choice);

        _host.IsLive(first).Should().BeTrue();
        _host.IsLive(second).Should().BeFalse();
    }

    [Fact]
    public async Task ReplacedSessionOfAnotherUser_StaysAndTheLogNamesIt()
    {
        string foreign = RegisterSessionOfOtherUser();
        JObject choice = await _host.MakeChoiceAsync();
        choice["replaces_session_id"] = foreign;

        await _host.StartChoiceAsync(choice);

        _host.IsLive(foreign).Should().BeTrue();
        _log.Entries.Where(entry => entry.Level == LogLevel.Warning)
            .Select(entry => entry.Message)
            .Should()
            .Equal($"Ignored replaces_session_id {foreign}: it is a session of another user");
    }

    private async Task<(string First, string Second)> StartTwoAsync()
    {
        JObject choice = await _host.MakeChoiceAsync();
        JObject first = await _host.StartChoiceAsync(choice);
        JObject second = await _host.StartChoiceAsync(choice);
        return ($"{first["session_id"]}", $"{second["session_id"]}");
    }

    private void Watch(params string[] sessionIds)
    {
        ILiveSessionPresenceTracker tracker =
            _host.Services.GetRequiredService<ILiveSessionPresenceTracker>();
        foreach (string sessionId in sessionIds)
            tracker.OnSubscribed($"connection-of-{sessionId}", sessionId);
    }

    private async Task ReadPieceAsync(string sessionId)
    {
        _host.Sessions.TryGetRuntime(sessionId, out LiveRuntimeSession runtime).Should().BeTrue();
        string folder = runtime.ScratchDirectory ?? "";
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "seg_00000.ts"), "piece");

        string piece = await _host.Viewer.GetStringAsync(
            $"{LiveStartHost.SessionsUrl}/{sessionId}/segment/0/0.ts"
        );
        piece.Should().Be("piece");
    }

    private string RegisterSessionOfOtherUser()
    {
        LiveQuality quality = new(
            Id: "1080p",
            Label: "1080p",
            Width: 1920,
            Height: 1080,
            Codec: VideoCodecType.H264,
            BitrateKbps: 6000,
            Encoder: "libx264",
            IsHardwareAccelerated: false,
            ExpectedSpeed: 2,
            CanRealtime: true
        );
        LiveSession session = new(Ulid.NewUlid().ToString(), quality);
        _host.Sessions.Register(session, TimeSpan.FromSeconds(6));
        _host
            .Services.GetRequiredService<ISessionManager>()
            .RegisterSession(session, TestAuthHandler.SecondaryUserId.ToString());
        return session.SessionId;
    }
}
