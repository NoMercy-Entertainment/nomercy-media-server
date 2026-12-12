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

using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NoMercy.Api.Hubs;
using NoMercy.Api.Services.Music;
using NoMercy.Api.Services.Video;
using NoMercy.Authorization;
using Xunit;

namespace NoMercy.Tests.Api;

[Trait("Category", "Unit")]
public class HubCommandInvalidInputTests
{
    [Fact]
    public async Task CastHub_RejectsNullTimeBeforeRouting()
    {
        CastHub hub = NewHub<CastHub>();
        HubCommandResult result = await hub.Time(null!);
        AssertInvalid(result);
    }

    [Fact]
    public async Task DeviceHub_RejectsNullCapabilitiesBeforeLookingUpDevice()
    {
        DeviceHub hub = NewHub<DeviceHub>();
        HubCommandResult result = await hub.DeclareCapabilities(null!);
        AssertInvalid(result);
    }

    [Fact]
    public void LiveTranscodeHub_RejectsEmptySessionBeforeLookingUpRuntime()
    {
        LiveTranscodeHub hub = NewHub<LiveTranscodeHub>();
        HubCommandResult result = hub.ReportPlayhead("", 5);
        AssertInvalid(result);
    }

    [Fact]
    public async Task MusicStartPlayback_MissingIds_IsRefusedBeforeLookingUpUser()
    {
        MusicPlaybackCommands commands = NewMusicCommands();
        HubCommandResult result = await commands.StartPlaybackCommand(null, null, null);
        AssertInvalid(result);
    }

    [Fact]
    public async Task PluginHub_RejectsMalformedPluginIdBeforeJoiningGroup()
    {
        PluginHub hub = NewHub<PluginHub>();
        HubCommandResult result = await hub.Subscribe("not-a-ulid");
        AssertInvalid(result);
    }

    [Fact]
    public async Task VideoSetTime_NullProgress_IsRefusedBeforeLookingUpUser()
    {
        VideoPlaybackCommands commands = NewVideoCommands();
        HubCommandResult result = await commands.SetTime(null!);
        AssertInvalid(result);
    }

    [Theory]
    [InlineData("volume", 101)]
    [InlineData("seek", -1)]
    [InlineData("item", -1)]
    public async Task VideoPlaybackCommand_OutOfRangeData_IsRefused(string command, int data)
    {
        VideoPlaybackCommands commands = NewVideoCommands();
        HubCommandResult result = await commands.PlaybackCommand(command, data);
        AssertInvalid(result);
    }

    private static VideoPlaybackCommands NewVideoCommands() =>
        new(
            Unbuilt<VideoPlaybackParts>(),
            Mock.Of<IUserCache>(),
            NullLogger.Instance,
            new(Guid.NewGuid(), "connection", "en", "US", null, null, "/videoHub")
        );

    private static MusicPlaybackCommands NewMusicCommands() =>
        new(
            Unbuilt<MusicPlaybackParts>(),
            Mock.Of<IUserCache>(),
            NullLogger.Instance,
            new(Guid.NewGuid(), "connection", "en", "US", null, null, "/musicHub")
        );

    private static T NewHub<T>()
        where T : class => Unbuilt<T>();

    // An object whose constructor never ran: the input checks must refuse before touching it.
    private static T Unbuilt<T>()
        where T : class => (T)RuntimeHelpers.GetUninitializedObject(typeof(T));

    private static void AssertInvalid(HubCommandResult result)
    {
        Assert.False(result.Ok);
        Assert.Equal("invalid_input", result.ErrorCode);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
    }
}
