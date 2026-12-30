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

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.Database.Models.Media;
using NoMercy.Encoder.LiveTranscode.Offers;
using MediaMetadata = NoMercy.Database.Models.Media.Metadata;

namespace NoMercy.Tests.Encoder.LiveTranscode.Offers;

public class SourceFactsReaderTests
{
    // The fields ffprobe 9.1 writes for these streams; what it leaves out is left out here.
    private const string Hdr10Mkv = """
        {"streams":[
          {"index":0,"codec_name":"hevc","profile":"Main 10","codec_type":"video","width":3840,"height":1608,
           "pix_fmt":"yuv420p10le","level":153,"color_transfer":"smpte2084","color_primaries":"bt2020",
           "field_order":"progressive","r_frame_rate":"24000/1001","avg_frame_rate":"24000/1001","disposition":{"attached_pic":0}},
          {"index":1,"codec_name":"dts","profile":"DTS-HD MA","codec_type":"audio","sample_rate":"48000","channels":8,
           "bits_per_raw_sample":"24","tags":{"language":"eng"}},
          {"index":2,"codec_name":"aac","profile":"LC","codec_type":"audio","sample_rate":"48000","channels":2,
           "bit_rate":"192000","tags":{"language":"und"}}],
         "format":{"format_name":"matroska,webm","bit_rate":"25123456"}}
        """;

    // An fMP4 init segment has no frames, so ffprobe states no rate, no transfer and no field order.
    private const string InitSegment = """
        {"streams":[{"index":0,"codec_name":"h264","profile":"High","codec_type":"video","width":1920,"height":1080,
           "pix_fmt":"yuv420p","level":40,"r_frame_rate":"16000/1","avg_frame_rate":"0/0"}],"format":{}}
        """;

    [Fact]
    public void ReadVideo_Hdr10Mkv_StatesEveryFactFfprobeGives()
    {
        SourceFactsReader
            .ReadVideo(JObject.Parse(Hdr10Mkv))
            .Should()
            .Be(
                new VideoFacts
                {
                    Codec = "H265",
                    Profile = "Main 10",
                    Level = "5.1",
                    Width = 3840,
                    Height = 1608,
                    FrameRate = 23.976,
                    BitDepth = 10,
                    Chroma = "420",
                    Range = "hdr10",
                    Interlaced = false,
                }
            );
    }

    [Fact]
    public void ReadVideo_InitSegment_LeavesUnstatedFactsUnknown()
    {
        SourceFactsReader
            .ReadVideo(JObject.Parse(InitSegment))
            .Should()
            .Be(
                new VideoFacts
                {
                    Codec = "H264",
                    Profile = "High",
                    Level = "4.0",
                    Width = 1920,
                    Height = 1080,
                    BitDepth = 8,
                    Chroma = "420",
                }
            );
    }

    [Theory]
    [InlineData(8, 1, "8.1")]
    [InlineData(8, 4, "8.4")]
    [InlineData(7, 6, "7")]
    [InlineData(5, 0, "5")]
    public void ReadVideo_DolbyVision_NamesTheVersion(
        int profile,
        int compatibility,
        string version
    )
    {
        JObject ffprobe = JObject.Parse(Hdr10Mkv);
        ffprobe["streams"]![0]!["side_data_list"] = new JArray(
            new JObject
            {
                ["side_data_type"] = "DOVI configuration record",
                ["dv_profile"] = profile,
                ["dv_bl_signal_compatibility_id"] = compatibility,
            }
        );

        VideoFacts? facts = SourceFactsReader.ReadVideo(ffprobe);

        (facts?.Range, facts?.HdrVersion).Should().Be(("dolbyvision", version));
    }

    [Theory]
    [InlineData("1:1", 0, null, null)]
    [InlineData("0:1", 0, null, null)]
    [InlineData("4:3", 0, 2560, 1080)]
    [InlineData("1:1", -90, 1080, 1920)]
    [InlineData("1:1", 180, null, null)]
    public void ReadVideo_WidePixelsOrARotation_StatesTheSizeOnScreen(
        string pixelShape,
        int rotation,
        int? displayWidth,
        int? displayHeight
    )
    {
        JObject ffprobe = JObject.Parse(InitSegment);
        ffprobe["streams"]![0]!["sample_aspect_ratio"] = pixelShape;
        ffprobe["streams"]![0]!["side_data_list"] = new JArray(
            new JObject { ["side_data_type"] = "Display Matrix", ["rotation"] = rotation }
        );

        VideoFacts? facts = SourceFactsReader.ReadVideo(ffprobe);

        (facts?.Width, facts?.Height).Should().Be((1920, 1080));
        (facts?.DisplayWidth, facts?.DisplayHeight).Should().Be((displayWidth, displayHeight));
    }

    [Fact]
    public void ReadVideo_OnlyCoverArt_IsNoPicture()
    {
        JObject ffprobe = JObject.Parse(InitSegment);
        ffprobe["streams"]![0]!["disposition"] = new JObject { ["attached_pic"] = 1 };

        SourceFactsReader.ReadVideo(ffprobe).Should().BeNull();
    }

    [Fact]
    public void ReadSound_TwoTracks_KeepsTheOrderAndTheVersions()
    {
        SourceFactsReader
            .ReadSound(JObject.Parse(Hdr10Mkv))
            .Should()
            .Equal(
                new SoundFacts
                {
                    Codec = "Dts",
                    Version = "hd_ma",
                    Channels = 8,
                    SampleRateHz = 48000,
                    BitDepth = 24,
                    Language = "eng",
                },
                new SoundFacts
                {
                    Codec = "Aac",
                    Version = "lc",
                    Channels = 2,
                    SampleRateHz = 48000,
                    BitrateKbps = 192,
                }
            );
    }

    [Fact]
    public void Metadata_WithFacts_SendsTheSameQualitiesAndSoundAsWithout()
    {
        IVideo video = new()
        {
            Width = 1920,
            Height = 1080,
            FileName = "/video_1920x1080/a.m3u8",
        };
        IAudio audio = new()
        {
            Language = "eng",
            Codec = "aac",
            FileName = "/audio_eng/a.m3u8",
        };
        MediaMetadata before = new() { Video = [video], Audio = [audio] };
        MediaMetadata after = new()
        {
            StoredVideos =
            [
                new()
                {
                    Width = 1920,
                    Height = 1080,
                    FileName = "/video_1920x1080/a.m3u8",
                    Container = "hls_ts",
                    Facts = SourceFactsReader.ReadVideo(JObject.Parse(InitSegment)),
                },
                new() { FileName = "/film.mp4", IsSourceFile = true },
            ],
            StoredAudios =
            [
                new()
                {
                    Language = "eng",
                    Codec = "aac",
                    FileName = "/audio_eng/a.m3u8",
                    Facts = new() { Channels = 2 },
                },
                new() { FileName = "/film.mp4", IsSourceFile = true },
            ],
        };

        JsonConvert
            .SerializeObject(after.Video)
            .Should()
            .Be(JsonConvert.SerializeObject(before.Video));
        JsonConvert
            .SerializeObject(after.Audio)
            .Should()
            .Be(JsonConvert.SerializeObject(before.Audio));
        after.StoredVideos[0].Facts?.BitDepth.Should().Be(8);
        after.StoredAudios[0].Facts?.Channels.Should().Be(2);
    }
}
