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

public class PlaylistGeneratorBandwidthTests
{
    private static readonly VideoOutputPlan Video = new(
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
    );

    private static readonly AudioOutputPlan English = new(
        "aac",
        192,
        2,
        48000,
        StreamAction.Transcode,
        "eng",
        "0:a:0"
    );

    private static readonly AudioOutputPlan Japanese = new(
        "aac",
        640,
        6,
        48000,
        StreamAction.Transcode,
        "jpn",
        "0:a:1"
    );

    private static readonly AudioOutputPlan Dolby = new(
        "eac3",
        768,
        6,
        48000,
        StreamAction.Transcode,
        "eng",
        "0:a:0"
    );

    private static string Generate(params (AudioOutputPlan Plan, VariantMetrics Metrics)[] tracks)
    {
        OutputPlan plan = new(
            Format: OutputFormat.Hls,
            VideoOutputs: [Video],
            AudioOutputs: [.. tracks.Select(track => track.Plan)],
            SubtitleOutputs: [],
            Thumbnails: null
        );

        return new PlaylistGenerator().GenerateMasterPlaylist(
            plan,
            "Test.Title",
            new() { [PlaylistGenerator.VideoVariantKey(Video)] = new(5_000_000, 4_500_000) },
            tracks.ToDictionary(
                track => PlaylistGenerator.AudioVariantKey(track.Plan),
                track => track.Metrics
            )
        );
    }

    private static string VersionLine(string master, string groupId) =>
        master
            .Split('\n')
            .Single(line =>
                line.StartsWith("#EXT-X-STREAM-INF:", StringComparison.Ordinal)
                && line.Contains($"AUDIO=\"{groupId}\"", StringComparison.Ordinal)
            );

    [Fact]
    public void GenerateMasterPlaylist_HeavierSecondSoundTrack_CountsInBandwidth()
    {
        string master = Generate(
            (English, new(800_000, 180_000)),
            (Japanese, new(700_000, 640_000))
        );

        VersionLine(master, "audio_aac")
            .Should()
            .StartWith("#EXT-X-STREAM-INF:BANDWIDTH=5800000,AVERAGE-BANDWIDTH=5140000,");
    }

    [Fact]
    public void GenerateMasterPlaylist_TwoSoundGroups_EachCountsItsOwnHeaviestTrack()
    {
        string master = Generate(
            (English, new(192_000, 180_000)),
            (Japanese, new(700_000, 640_000)),
            (Dolby, new(900_000, 768_000))
        );

        VersionLine(master, "audio_aac")
            .Should()
            .StartWith("#EXT-X-STREAM-INF:BANDWIDTH=5700000,AVERAGE-BANDWIDTH=5140000,");
        VersionLine(master, "audio_eac3")
            .Should()
            .StartWith("#EXT-X-STREAM-INF:BANDWIDTH=5900000,AVERAGE-BANDWIDTH=5268000,");
    }
}
