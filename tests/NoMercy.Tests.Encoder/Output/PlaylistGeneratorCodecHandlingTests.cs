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

using NoMercy.Encoder.BuildingBlocks;
using NoMercy.Encoder.Codecs;
using NoMercy.Encoder.Output;
using NoMercy.Encoder.Pipeline;

namespace NoMercy.Tests.Encoder.Output;

public class PlaylistGeneratorCodecHandlingTests
{
    [Fact]
    public void GenerateMasterPlaylist_MultipleVideoResolutions_BandwidthsDistinct()
    {
        OutputPlan plan = new(
            Format: OutputFormat.Hls,
            VideoOutputs:
            [
                new(
                    1920,
                    1080,
                    "libx264",
                    23,
                    8000,
                    "medium",
                    "high",
                    "4.0",
                    false,
                    "yuv420p",
                    "[v0]",
                    new()
                ),
                new(
                    1280,
                    720,
                    "libx264",
                    23,
                    4000,
                    "medium",
                    "high",
                    "3.1",
                    false,
                    "yuv420p",
                    "[v1]",
                    new()
                ),
            ],
            AudioOutputs: [new("aac", 192, 2, 48000, StreamAction.Transcode, "eng", "0:a:0")],
            SubtitleOutputs: [],
            Thumbnails: null
        );

        Dictionary<string, VariantMetrics> videoMetrics = new()
        {
            [PlaylistGenerator.VideoVariantKey(plan.VideoOutputs[0])] = new(8_000_000, 6_500_000),
            [PlaylistGenerator.VideoVariantKey(plan.VideoOutputs[1])] = new(3_000_000, 2_400_000),
        };

        Dictionary<string, VariantMetrics> audioMetrics = plan.AudioOutputs.ToDictionary(
            PlaylistGenerator.AudioVariantKey,
            _ => new VariantMetrics(192_000, 180_000)
        );

        string master = new PlaylistGenerator().GenerateMasterPlaylist(
            plan,
            "Test.Title",
            videoMetrics,
            audioMetrics
        );

        master.Should().Contain("BANDWIDTH=8192000");
        master.Should().Contain("BANDWIDTH=3192000");
    }
}
