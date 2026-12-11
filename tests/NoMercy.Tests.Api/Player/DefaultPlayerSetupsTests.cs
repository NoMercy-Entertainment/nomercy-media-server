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

using NoMercy.Api.Components.Player;
using Xunit;

namespace NoMercy.Tests.Api.Player;

/// <summary>The server's player setups (SPEC 12.3): today's plugins, in today's order, as pure data.</summary>
[Trait("Category", "Player")]
public class DefaultPlayerSetupsTests
{
    // The lists of SPEC 12.5; each app's built-in copy for an old server must equal them.
    [Fact]
    public void TheVideoSetup_LoadsTodaysWebAndKmpPlugins_InOrder()
    {
        Assert.Equal(
            [
                "sync",
                "video-preferences",
                "volume-memory",
                "subtitle-overlay",
                "audio-focus",
                "message",
                "touch-zones",
                "cast-sender",
                "desktop-ui",
                "tv-key-handler",
                "key-handler",
                "live-source",
                "preview-thumbnails",
                "subtitles-ass",
                "media-session",
            ],
            DefaultPlayerSetups.Video(hasSegments: false).Plugins.Select(plugin => plugin.Id)
        );
    }

    [Fact]
    public void ATitleWithMarkers_AlsoGetsSegmentSkip_AfterTheTouchZones()
    {
        List<string> ids =
        [
            .. DefaultPlayerSetups.Video(hasSegments: true).Plugins.Select(plugin => plugin.Id),
        ];

        Assert.Equal(ids.IndexOf("touch-zones") + 1, ids.IndexOf("segment-skip"));
    }

    [Fact]
    public void TheMusicSetup_LoadsTodaysWebAndKmpPlugins_InOrder()
    {
        Assert.Equal(
            [
                "audio-focus",
                "volume-memory",
                "media-session",
                "auto-advance",
                "music-connect",
                "lyrics",
                "visualizer-library",
                "key-handler",
            ],
            DefaultPlayerSetups.Music().Plugins.Select(plugin => plugin.Id)
        );
    }

    [Fact]
    public void TheTouchZones_SeekTenSeconds()
    {
        PlayerPluginEntry touch = DefaultPlayerSetups
            .Video(hasSegments: false)
            .Plugins.Single(plugin => plugin.Id == "touch-zones");

        Assert.Equal(10, touch.Settings!["seek_seconds"]);
    }

    // Today's web and kmp players load these on every device, so the default list sets no rule for them.
    [Theory]
    [InlineData("desktop-ui")]
    [InlineData("key-handler")]
    [InlineData("touch-zones")]
    public void TheControlPlugins_LoadOnEveryDevice_AsTodaysPlayersDo(string id)
    {
        PlayerPluginEntry entry = DefaultPlayerSetups
            .Video(hasSegments: false)
            .Plugins.Single(plugin => plugin.Id == id);

        Assert.Null(entry.When);
    }

    [Fact]
    public void TheMusicKeyHandler_LoadsOnEveryDevice_AsTodaysPlayersDo()
    {
        PlayerPluginEntry keys = DefaultPlayerSetups
            .Music()
            .Plugins.Single(plugin => plugin.Id == "key-handler");

        Assert.Null(keys.When);
    }

    [Fact]
    public void TheBareSetup_HasNoPlugins()
    {
        PlayerSetup bare = PlayerSetup.Bare();

        Assert.Equal("bare", bare.Name);
        Assert.Empty(bare.Plugins);
        Assert.Empty(bare.Overlays);
    }

    [Fact]
    public void APage_CanBuildItsOwnSetup_FromTheDefault()
    {
        PlayerSetup own = DefaultPlayerSetups
            .Music()
            .Without("lyrics")
            .With(new PlayerPluginEntry("scrobble"));

        Assert.DoesNotContain(own.Plugins, plugin => plugin.Id == "lyrics");
        Assert.Equal("scrobble", own.Plugins[^1].Id);
        Assert.Contains(DefaultPlayerSetups.Music().Plugins, plugin => plugin.Id == "lyrics");
    }

    [Fact]
    public void EverySetting_IsPureData()
    {
        IEnumerable<object> settings = DefaultPlayerSetups
            .Video(hasSegments: true)
            .Plugins.Concat(DefaultPlayerSetups.Music().Plugins)
            .SelectMany(plugin => plugin.Settings?.Values ?? []);

        Assert.All(settings, value => Assert.False(value is Delegate));
    }
}
