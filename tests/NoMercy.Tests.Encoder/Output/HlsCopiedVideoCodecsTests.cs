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

using NoMercy.Encoder.Output;

namespace NoMercy.Tests.Encoder.Output;

/// <summary>Older masters of a copied video list the audio codec alone, which the repair drops.</summary>
public class HlsCopiedVideoCodecsTests
{
    private const string BrokenLine =
        "#EXT-X-STREAM-INF:BANDWIDTH=100,RESOLUTION=1920x800,FRAME-RATE=23.976,CODECS=\"mp4a.40.2\",VIDEO-RANGE=SDR,AUDIO=\"audio_aac\"";

    private static string Master(string streamInf) =>
        $"#EXTM3U\r\n{streamInf}\r\nvideo_1920x800_SDR/video_1920x800_SDR.m3u8\r\n";

    [Fact]
    public void Repair_drops_an_audio_only_codecs_attribute_and_keeps_the_rest()
    {
        string repaired = HlsMasterAudioOnlyCodecsRepair.DropAudioOnlyCodecs(Master(BrokenLine));

        Assert.DoesNotContain("CODECS=", repaired, StringComparison.Ordinal);
        Assert.Contains(
            "FRAME-RATE=23.976,VIDEO-RANGE=SDR,AUDIO=\"audio_aac\"\r\n",
            repaired,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void Repair_leaves_a_master_with_a_video_codec_alone()
    {
        string master = Master(
            "#EXT-X-STREAM-INF:BANDWIDTH=100,RESOLUTION=1920x800,CODECS=\"avc1.640028,mp4a.40.2\""
        );

        Assert.Same(master, HlsMasterAudioOnlyCodecsRepair.DropAudioOnlyCodecs(master));
    }

    [Fact]
    public void Repair_leaves_a_real_audio_only_variant_alone()
    {
        string master = Master("#EXT-X-STREAM-INF:BANDWIDTH=100,CODECS=\"mp4a.40.2\"");

        Assert.Same(master, HlsMasterAudioOnlyCodecsRepair.DropAudioOnlyCodecs(master));
    }
}
