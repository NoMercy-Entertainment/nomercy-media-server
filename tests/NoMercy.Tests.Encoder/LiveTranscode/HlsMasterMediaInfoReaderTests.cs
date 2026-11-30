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

using NoMercy.Encoder.Analysis;
using NoMercy.Encoder.LiveTranscode;

namespace NoMercy.Tests.Encoder.LiveTranscode;

public class HlsMasterMediaInfoReaderTests
{
    private static string Master(string groupId, string mediaExtra = "") =>
        "#EXTM3U\n"
        + $"#EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID=\"{groupId}\",LANGUAGE=\"eng\",URI=\"a/playlist.m3u8\"{mediaExtra}\n"
        + $"#EXT-X-STREAM-INF:BANDWIDTH=4000000,CODECS=\"avc1.640028\",RESOLUTION=1920x1080,VIDEO-RANGE=SDR,AUDIO=\"{groupId}\"\n"
        + "v/playlist.m3u8\n";

    [Theory]
    [InlineData("audio_eac3", "eac3")]
    [InlineData("audio_ac3", "ac3")]
    [InlineData("audio_aac", "aac")]
    public void TryRead_VideoOnlyCodecs_TakesAudioCodecFromTheAudioGroup(
        string groupId,
        string expected
    )
    {
        IReadOnlyList<MediaInfo>? result = HlsMasterMediaInfoReader.TryRead(
            Master(groupId),
            "master.m3u8"
        );

        result.Should().NotBeNull();
        result![0].AudioStreams.Should().ContainSingle().Which.Codec.Should().Be(expected);
    }

    private const string RealHevcMaster =
        "#EXTM3U\n#EXT-X-VERSION:7\n#EXT-X-INDEPENDENT-SEGMENTS\n\n"
        + "#EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID=\"audio_dts\",LANGUAGE=\"eng\",AUTOSELECT=YES,DEFAULT=YES,CHANNELS=\"6\",URI=\"audio_eng_dts/audio_eng_dts.m3u8\",NAME=\"English\"\n"
        + "#EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID=\"audio_dts\",LANGUAGE=\"rus\",AUTOSELECT=YES,DEFAULT=NO,CHANNELS=\"6\",URI=\"audio_rus_dts_1/audio_rus_dts_1.m3u8\",NAME=\"Russian\"\n"
        + "#EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID=\"audio_ac3\",LANGUAGE=\"rus\",AUTOSELECT=YES,DEFAULT=YES,CHANNELS=\"6\",URI=\"audio_rus_ac3/audio_rus_ac3.m3u8\",NAME=\"Russian\"\n"
        + "#EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID=\"audio_ac3\",LANGUAGE=\"ukr\",AUTOSELECT=YES,DEFAULT=NO,CHANNELS=\"2\",URI=\"audio_ukr_ac3/audio_ukr_ac3.m3u8\",NAME=\"Ukrainian\"\n"
        + "#EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID=\"audio_aac\",LANGUAGE=\"eng\",AUTOSELECT=YES,DEFAULT=YES,CHANNELS=\"2\",URI=\"audio_eng_aac/audio_eng_aac.m3u8\",NAME=\"English\"\n"
        + "#EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID=\"audio_aac\",LANGUAGE=\"rus\",AUTOSELECT=YES,DEFAULT=NO,CHANNELS=\"2\",URI=\"audio_rus_aac_1/audio_rus_aac_1.m3u8\",NAME=\"Russian\"\n"
        + "#EXT-X-STREAM-INF:BANDWIDTH=16341123,AVERAGE-BANDWIDTH=13352676,RESOLUTION=1920x1080,FRAME-RATE=23.976,CODECS=\"hvc1.2.4.L120.B0,dtsc\",VIDEO-RANGE=SDR,AUDIO=\"audio_dts\",CLOSED-CAPTIONS=NONE\n"
        + "video_1920x1080_SDR/video_1920x1080_SDR.m3u8\n"
        + "#EXT-X-STREAM-INF:BANDWIDTH=11590659,AVERAGE-BANDWIDTH=10089147,RESOLUTION=1920x1080,FRAME-RATE=23.976,CODECS=\"hvc1.2.4.L120.B0,ac-3\",VIDEO-RANGE=SDR,AUDIO=\"audio_ac3\",CLOSED-CAPTIONS=NONE\n"
        + "video_1920x1080_SDR/video_1920x1080_SDR.m3u8\n"
        + "#EXT-X-STREAM-INF:BANDWIDTH=11146273,AVERAGE-BANDWIDTH=9644147,RESOLUTION=1920x1080,FRAME-RATE=23.976,CODECS=\"hvc1.2.4.L120.B0,mp4a.40.2\",VIDEO-RANGE=SDR,AUDIO=\"audio_aac\",CLOSED-CAPTIONS=NONE\n"
        + "video_1920x1080_SDR/video_1920x1080_SDR.m3u8\n";

    [Fact]
    public void TryRead_RealHevcMasterWithDtsAc3AndAacVariants_ReadsEveryVariantsAudioCodec()
    {
        IReadOnlyList<MediaInfo>? result = HlsMasterMediaInfoReader.TryRead(
            RealHevcMaster,
            "master.m3u8"
        );

        result.Should().NotBeNull();
        result!
            .Select(variant => variant.AudioStreams.Single().Codec)
            .Should()
            .Equal("dts", "ac3", "aac");
    }

    [Fact]
    public void TryRead_AudioGroupWithUnknownCodec_ReturnsNullSoTheFileIsProbed()
    {
        IReadOnlyList<MediaInfo>? result = HlsMasterMediaInfoReader.TryRead(
            Master("audio_mystery"),
            "master.m3u8"
        );

        result.Should().BeNull();
    }
}
