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

using NoMercy.Database.Models.Media;
using NoMercy.Encoder.LiveTranscode.Offers;

namespace NoMercy.Tests.Encoder.LiveTranscode.Offers;

public class HlsMasterVariantReaderTests
{
    private const string TwoSoundGroups = """
        #EXTM3U
        #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="audio_aac",LANGUAGE="eng",NAME="English",CHANNELS="2",URI="audio_eng_aac/audio_eng_aac.m3u8"
        #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="audio_eac3",LANGUAGE="eng",NAME="English",CHANNELS="16/JOC",URI="audio_eng_eac3/audio_eng_eac3.m3u8"
        #EXT-X-STREAM-INF:BANDWIDTH=6200000,AVERAGE-BANDWIDTH=5128000,RESOLUTION=1920x1080,FRAME-RATE=23.976,CODECS="avc1.640028,mp4a.40.2",VIDEO-RANGE=SDR,AUDIO="audio_aac"
        video_1920x1080_SDR/video_1920x1080_SDR.m3u8
        #EXT-X-STREAM-INF:BANDWIDTH=6900000,AVERAGE-BANDWIDTH=5768000,RESOLUTION=1920x1080,FRAME-RATE=23.976,CODECS="avc1.640028,ec-3",VIDEO-RANGE=SDR,AUDIO="audio_eac3"
        video_1920x1080_SDR/video_1920x1080_SDR.m3u8
        """;

    private static HlsMasterVariant ReadOne(string attributes) =>
        HlsMasterVariantReader
            .Read($"#EXTM3U\n#EXT-X-STREAM-INF:{attributes}\nvideo/video.m3u8\n")
            .Should()
            .ContainSingle()
            .Subject;

    [Fact]
    public void Read_OnePictureInTwoSoundGroups_GivesOneVariantWithTheSoundOfBoth()
    {
        HlsMasterVariant variant = HlsMasterVariantReader
            .Read(TwoSoundGroups)
            .Should()
            .ContainSingle()
            .Subject;

        variant.Uri.Should().Be("video_1920x1080_SDR/video_1920x1080_SDR.m3u8");
        variant.CodecTag.Should().Be("avc1.640028");
        variant.TotalKbps.Should().Be(5768);
        variant
            .Video.Should()
            .Be(
                new VideoFacts
                {
                    Codec = "H264",
                    Width = 1920,
                    Height = 1080,
                    FrameRate = 23.976,
                    BitDepth = 8,
                    Range = "sdr",
                }
            );
        variant
            .Sound.Should()
            .Equal(
                new HlsMasterSound(
                    "audio_eng_aac/audio_eng_aac.m3u8",
                    new SoundFacts
                    {
                        Codec = "Aac",
                        Channels = 2,
                        Language = "eng",
                    }
                ),
                // The 16 in 16/JOC counts sound objects, not channels.
                new HlsMasterSound(
                    "audio_eng_eac3/audio_eng_eac3.m3u8",
                    new SoundFacts
                    {
                        Codec = "Eac3",
                        Version = "joc",
                        Language = "eng",
                    }
                )
            );
    }

    [Fact]
    public void Read_FrameRateWithCommaOfAnOldMaster_KeepsTheRateAndTheCodec()
    {
        HlsMasterVariant variant = ReadOne(
            "BANDWIDTH=5000000,RESOLUTION=1280x720,FRAME-RATE=23,976,CODECS=\"avc1.64001f,mp4a.40.2\",VIDEO-RANGE=SDR"
        );

        variant.Video.FrameRate.Should().Be(23.976);
        variant.Video.Codec.Should().Be("H264");
    }

    [Theory]
    [InlineData("hvc1.2.4.L150.90", "PQ", null, null)] // HDR10 or Dolby Vision, 8 or 10 bits.
    [InlineData("hvc1.2.4.L150.90", "HLG", "hlg", null)]
    [InlineData("hvc1.1.6.L120.90", "SDR", "sdr", 8)]
    [InlineData("avc1.640028", "PQ", null, 8)] // An old writer marked H.264 as HDR.
    [InlineData("avc1.640028", "HLG", null, 8)]
    [InlineData("avc1.6e0028", "SDR", "sdr", null)]
    [InlineData("av01.0.08M.10", "SDR", "sdr", 10)]
    public void Read_CodecAndRange_StatesOnlyWhatTheMasterProves(
        string codecTag,
        string videoRange,
        string? range,
        int? bitDepth
    )
    {
        HlsMasterVariant variant = ReadOne(
            $"BANDWIDTH=5000000,RESOLUTION=1920x1080,CODECS=\"{codecTag}\",VIDEO-RANGE={videoRange}"
        );

        variant.Video.Range.Should().Be(range);
        variant.Video.BitDepth.Should().Be(bitDepth);
    }

    [Fact]
    public void Read_SoundWithoutARendition_IsInThePictureWithUnknownChannels()
    {
        ReadOne("BANDWIDTH=5000000,RESOLUTION=1280x720,CODECS=\"avc1.64001f,mp4a.40.2\"")
            .Sound.Should()
            .Equal(new HlsMasterSound(null, new SoundFacts { Codec = "Aac" }));
    }

    [Fact]
    public void Read_MasterWithoutCodecs_LeavesTheCodecUnknown()
    {
        HlsMasterVariant variant = ReadOne("BANDWIDTH=5000000,RESOLUTION=1280x720");

        variant.Video.Should().Be(new VideoFacts { Width = 1280, Height = 720 });
        variant.CodecTag.Should().BeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not a playlist")]
    [InlineData("#EXTM3U\n#EXTINF:6.0,\nseg_0.ts\n")]
    public void Read_NoMaster_IsEmpty(string? text) =>
        HlsMasterVariantReader.Read(text).Should().BeEmpty();
}
