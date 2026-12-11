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

namespace NoMercy.Api.Components.Player;

/// <summary>
/// The setups that cover today's web and KMP players, one ID per feature (SPEC 12.5).
/// The app resolves each "when" for its own screen and input.
/// </summary>
public static class DefaultPlayerSetups
{
    private const int TouchSeekSeconds = 10;

    // Today's players load the control bar, the key handler and the touch zones on every device,
    // so those entries carry no rule. A custom setup may still limit any entry with "when".
    private static readonly PlayerWhen TvScreens = new(["tv", "cast"], []);

    /// <summary>The watch page player. A title with intro or credit markers also gets segment skip.</summary>
    public static PlayerSetup Video(bool hasSegments) =>
        new(
            "default-video",
            [
                new("sync", Services: ["videoHub", "playbackFailureReport"]),
                new("video-preferences"),
                new("volume-memory"),
                new("subtitle-overlay"),
                new("audio-focus"),
                new("message"),
                new(
                    "touch-zones",
                    new Dictionary<string, object> { ["seek_seconds"] = TouchSeekSeconds }
                ),
                .. SegmentSkip(hasSegments),
                new("cast-sender", Services: ["castSender", "pause"]),
                new("desktop-ui"),
                new("tv-key-handler", When: TvScreens),
                new("key-handler"),
                new("live-source"),
                new("preview-thumbnails"),
                new("subtitles-ass"),
                new("media-session", Services: ["mediaSession"]),
            ],
            []
        );

    /// <summary>The music player.</summary>
    public static PlayerSetup Music() =>
        new(
            "default-music",
            [
                new("audio-focus"),
                new("volume-memory"),
                new("media-session", Services: ["mediaSession"]),
                new("auto-advance"),
                new("music-connect"),
                new("lyrics", Services: ["serverUrl"]),
                new("visualizer-library", Services: ["http", "serverKey"]),
                new("key-handler"),
            ],
            []
        );

    private static PlayerPluginEntry[] SegmentSkip(bool hasSegments) =>
        hasSegments switch
        {
            true => [new("segment-skip", Services: ["segments"])],
            false => [],
        };
}
