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

using System.Text.Json.Nodes;
using Moq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.Database.Models.Media;
using NoMercy.Encoder.Codecs;
using NoMercy.Encoder.Hardware;
using NoMercy.Encoder.LiveTranscode;
using NoMercy.Encoder.LiveTranscode.Offers;
using NoMercy.Tests.Common.Contracts.Handshake;

namespace NoMercy.Tests.Encoder.LiveTranscode.Offers;

public class OfferBuilderTests
{
    internal const string FileId = "01JGFILE000000000000000001";
    private const string OtherFileId = "01JGFILE000000000000000002";
    private const long Megabyte = 1_000_000;

    // A processor that makes H.264 up to 1080p and H.265 up to 720p in time.
    private static readonly SpeedIndex Measured = new(
        new()
        {
            [new(VideoCodecType.H264, "libx264", 1920, null)] = new(70, 2.9, DateTime.UnixEpoch),
            [new(VideoCodecType.H264, "libx264", 1280, null)] = new(150, 6.2, DateTime.UnixEpoch),
            [new(VideoCodecType.H265, "libx265", 1920, null)] = new(20, 0.8, DateTime.UnixEpoch),
            [new(VideoCodecType.H265, "libx265", 1280, null)] = new(50, 2.1, DateTime.UnixEpoch),
        }
    );

    internal static readonly VideoFacts Hdr10Facts = new()
    {
        Codec = "H265",
        Profile = "Main 10",
        Width = 3840,
        Height = 1608,
        FrameRate = 23.976,
        BitDepth = 10,
        Chroma = "420",
        Range = "hdr10",
        Interlaced = false,
    };

    private static OfferBuilder MakeBuilder(SpeedIndex speeds)
    {
        HardwareCapabilities hardware = new(Gpus: [], CpuCores: 8);
        Mock<ISpeedIndexProvider> provider = new();
        provider.Setup(speed => speed.Current).Returns(speeds);
        return new(
            new(
                new LiveQualitySelector(new CodecResolver(new()), hardware),
                provider.Object,
                new ResourceBudget(hardware.Gpus, hardware.CpuCores)
            )
        );
    }

    internal static PlaybackOffer? Build(OfferSource main, params OfferSource[] others)
    {
        PlaybackOffer? offer = MakeBuilder(Measured).Build(main, others);
        if (offer is not null)
            HandshakeContract
                .FindOfferErrors(JsonConvert.SerializeObject(offer))
                .Should()
                .BeEmpty();
        return offer;
    }

    // An encoded film: one picture folder and two sound folders beside the master.
    internal static OfferSource MakeEncodedFilm(VideoFacts facts) =>
        new()
        {
            FileId = FileId,
            Url = "/share/film/film.m3u8",
            TracksUrl = $"/api/v1/streaming/offers/files/{FileId}/tracks",
            DurationSeconds = 1000,
            Videos =
            [
                new()
                {
                    Width = 3840,
                    Height = 1608,
                    FileName = "/video_3840x1608_HDR/video_3840x1608_HDR.m3u8",
                    FileSize = 2500 * Megabyte,
                    Container = "hls_fmp4",
                    VariantUri = "video_3840x1608_HDR/video_3840x1608_HDR.m3u8",
                    CodecTag = "hvc1.2.4.L150.90",
                    Facts = facts,
                },
            ],
            Sounds =
            [
                MakeSoundFolder("eng", "Eac3", channels: 6, megabytes: 80),
                MakeSoundFolder("jpn", "Aac", channels: 2, megabytes: 16),
            ],
        };

    private static StoredAudio MakeSoundFolder(
        string language,
        string codec,
        int channels,
        int megabytes
    ) =>
        new()
        {
            Language = language,
            FileName = $"/audio_{language}/audio_{language}.m3u8",
            FileSize = megabytes * Megabyte,
            Facts = new() { Codec = codec, Channels = channels },
        };

    internal static OfferSource MakeSingleFile(
        string fileId,
        VideoFacts? facts,
        double durationSeconds,
        params SoundFacts[] sounds
    ) =>
        new()
        {
            FileId = fileId,
            Url = $"/share/film/{fileId}.mkv",
            TracksUrl = $"/api/v1/streaming/offers/files/{fileId}/tracks",
            DurationSeconds = durationSeconds,
            Videos =
            [
                new()
                {
                    IsSourceFile = true,
                    FileName = $"/{fileId}.mkv",
                    Container = "mkv",
                    TotalKbps = 9500,
                    Facts = facts,
                },
            ],
            Sounds =
            [
                .. sounds.Select(sound => new StoredAudio
                {
                    IsSourceFile = true,
                    FileName = $"/{fileId}.mkv",
                    Facts = sound,
                }),
            ],
        };

    [Fact]
    public void Build_EncodedHdrFilm_OffersThePictureAsItIsAndTheTargetsThisMachineCanMake()
    {
        PlaybackOffer? offer = Build(MakeEncodedFilm(Hdr10Facts));

        string expected = $$"""
            {
              "contract": 1, "offer_id": "{{offer?.OfferId}}", "file_id": "{{FileId}}",
              "versions": [{
                "id": "v:{{FileId}}:video_3840x1608_HDR/video_3840x1608_HDR.m3u8",
                "url": "/share/film/film.m3u8",
                "variant_uri": "video_3840x1608_HDR/video_3840x1608_HDR.m3u8",
                "container": "hls_fmp4", "bitrate_kbps": 20640,
                "video": {"codec": "H265", "codec_tag": "hvc1.2.4.L150.90", "profile": "Main 10", "width": 3840, "height": 1608,
                          "frame_rate": 23.976, "bitrate_kbps": 20000, "bit_depth": 10, "range": "hdr10"},
                "sound": [{"codec": "Eac3", "channels": 6, "bitrate_kbps": 640, "language": "eng"},
                          {"codec": "Aac", "channels": 2, "bitrate_kbps": 128, "language": "jpn"}]
              }],
              "targets": [
                {{MakeTarget("H264", "1080p", 1920, 804, 8000)}},
                {{MakeTarget("H264", "720p", 1280, 536, 4000)}},
                {{MakeTarget("H265", "720p", 1280, 536, 4000)}},
                {{MakeAacTarget("H264", "1080p", 1920, 804, 8000)}},
                {{MakeAacTarget("H264", "720p", 1280, 536, 4000)}},
                {{MakeAacTarget("H265", "720p", 1280, 536, 4000)}},
                {"id": "t:copy:H265:3840x1608:hdr10", "container": "hls_fmp4", "bitrate_kbps": 20384,
                 "video_action": "copy", "sound_action": "encode",
                 "video": {"codec": "H265", "codec_tag": "hvc1.2.4.L150.90", "profile": "Main 10", "width": 3840, "height": 1608,
                           "frame_rate": 23.976, "bitrate_kbps": 20000, "bit_depth": 10, "range": "hdr10"},
                 "sound": [{{MadeSound}}]}
              ]
            }
            """;
        string written = JsonConvert.SerializeObject(offer);
        JsonNode
            .DeepEquals(JsonNode.Parse(written), JsonNode.Parse(expected))
            .Should()
            .BeTrue(written);
    }

    private static string MakeTarget(string codec, string tier, int width, int height, int kbps) =>
        $$"""
            {"id": "t:{{codec}}:{{tier}}", "container": "hls_ts", "bitrate_kbps": {{kbps + 640}},
             "video_action": "encode", "sound_action": "copy",
             "video": {"codec": "{{codec}}", "width": {{width}}, "height": {{height}}, "frame_rate": 23.976,
                       "bitrate_kbps": {{kbps}}, "bit_depth": 8, "range": "sdr"},
             "sound": [{"codec": "Eac3", "channels": 6, "bitrate_kbps": 640, "language": "eng"},
                       {"codec": "Aac", "channels": 2, "bitrate_kbps": 128, "language": "jpn"}]}
            """;

    private const string MadeSound = """
        {"codec": "Aac", "version": "lc", "channels": 6, "bitrate_kbps": 384, "language": "eng"},
        {"codec": "Aac", "version": "lc", "channels": 2, "bitrate_kbps": 128, "language": "jpn"}
        """;

    private static string MakeAacTarget(
        string codec,
        string tier,
        int width,
        int height,
        int kbps
    ) =>
        $$"""
            {"id": "t:{{codec}}:{{tier}}:aac", "container": "hls_ts", "bitrate_kbps": {{kbps
                + 384}},
             "video_action": "encode", "sound_action": "encode",
             "video": {"codec": "{{codec}}", "width": {{width}}, "height": {{height}}, "frame_rate": 23.976,
                       "bitrate_kbps": {{kbps}}, "bit_depth": 8, "range": "sdr"},
             "sound": [{{MadeSound}}]}
            """;

    [Fact]
    public void Build_SingleFile_EncodesEachSoundTrackToAtMostSixChannels()
    {
        PlaybackOffer? offer = Build(
            MakeSingleFile(
                FileId,
                Hdr10Facts,
                durationSeconds: 1000,
                new()
                {
                    Codec = "Dts",
                    Channels = 8,
                    Language = "eng",
                },
                new()
                {
                    Codec = "Eac3",
                    Channels = 6,
                    Language = "eng",
                },
                new()
                {
                    Codec = "Aac",
                    Channels = 1,
                    Language = "jpn",
                }
            )
        );

        offer?.Versions.Should().ContainSingle().Which.BitrateKbps.Should().Be(9500);
        offer!.Targets.Where(target => target.VideoAction == "encode").Should().HaveCount(3);
        offer.Targets[0].SoundAction.Should().Be("encode");
        offer.Targets[0].BitrateKbps.Should().Be(8384);
        offer
            .Targets[0]
            .Sound.Select(sound => (sound.Codec, sound.Channels, sound.BitrateKbps, sound.Language))
            .Should()
            .Equal(("Aac", 6, 384, "eng"), ("Aac", 6, 384, "eng"), ("Aac", 1, 64, "jpn"));
    }

    [Fact]
    public void Build_DolbyVisionWithoutBasePicture_HasNoTargetAndSaysWhy()
    {
        PlaybackOffer? offer = Build(
            MakeEncodedFilm(Hdr10Facts with { Range = "dolbyvision", HdrVersion = "5" })
        );

        offer!.Versions.Should().ContainSingle();
        offer.Targets.Should().BeEmpty();
        offer.NoTargetsReason.Should().Be("server_cannot_make");
    }

    [Fact]
    public void Build_MachineTooSlowForAnyTarget_OffersTheLightestOneAndSaysItIsSlow()
    {
        SpeedIndex slow = new(
            new()
            {
                [new(VideoCodecType.H264, "libx264", 1920, null)] = new(2, 0.08, default),
                [new(VideoCodecType.H265, "libx265", 1920, null)] = new(1, 0.04, default),
            }
        );

        PlaybackOffer? offer = MakeBuilder(slow).Build(MakeEncodedFilm(Hdr10Facts), []);

        // Beside it may stand the same picture with made sound, or the picture copied.
        OfferTarget target = offer!
            .Targets.Where(made => made.VideoAction == "encode" && !made.Id.EndsWith(":aac"))
            .Should()
            .ContainSingle()
            .Subject;
        target.Id.Should().Be("t:H264:480p");
        JObject.FromObject(target).Value<bool?>("slow").Should().BeTrue();
        offer.NoTargetsReason.Should().BeNull();
    }

    [Theory]
    [InlineData("mov,mp4,m4a,3gp,3g2,mj2", "isom", "film.mp4", true, "mp4")]
    [InlineData("mov,mp4,m4a,3gp,3g2,mj2", "qt  ", "film.mov", true, "mov")]
    [InlineData("mov,mp4,m4a,3gp,3g2,mj2", "M4A ", "song.m4a", false, "m4a")]
    [InlineData("matroska,webm", null, "film.mkv", true, "mkv")]
    [InlineData("matroska,webm", null, "film.WEBM", true, "webm")]
    [InlineData("mpegts", null, "film.m2ts", true, "m2ts")]
    [InlineData("mpegts", null, "film.ts", true, "ts")]
    [InlineData("flac", null, "song.flac", false, "flac")]
    [InlineData("nut", null, "film.nut", true, "other")]
    public void ContainerNameReader_NamesTheContainerAsTheContractDoes(
        string format,
        string? brand,
        string fileName,
        bool hasPicture,
        string expected
    )
    {
        JObject ffprobe = new()
        {
            ["format"] = new JObject
            {
                ["format_name"] = format,
                ["tags"] = new JObject { ["major_brand"] = brand },
            },
        };

        ContainerNameReader.Read(ffprobe, fileName, hasPicture).Should().Be(expected);
    }

    [Fact]
    public void Build_NotProbedYet_StatesOnlyWhatTheMasterProves()
    {
        OfferSource source = MakeEncodedFilm(Hdr10Facts) with
        {
            Videos =
            [
                new()
                {
                    FileName = "/video_1920x1080_SDR/video_1920x1080_SDR.m3u8",
                    FileSize = 500 * Megabyte,
                },
            ],
            Sounds =
            [
                new()
                {
                    Language = "eng",
                    FileName = "/audio_eng_aac/audio_eng_aac.m3u8",
                    FileSize = 16 * Megabyte,
                },
            ],
            MasterText = """
                #EXTM3U
                #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="audio_aac",LANGUAGE="eng",URI="audio_eng_aac/audio_eng_aac.m3u8"
                #EXT-X-STREAM-INF:BANDWIDTH=9000000,RESOLUTION=1920x1080,CODECS="hvc1.2.4.L120.90,mp4a.40.2",AUDIO="audio_aac"
                video_1920x1080_SDR/video_1920x1080_SDR.m3u8
                """,
        };

        PlaybackOffer? offer = Build(source);

        OfferVersion version = offer!.Versions.Should().ContainSingle().Subject;
        version.Container.Should().Be("other");
        version.BitrateKbps.Should().Be(4128);
        version
            .Video!.Unknown.Should()
            .BeEquivalentTo("bit_depth", "range", "frame_rate", "chroma", "interlaced");
        version.Sound.Should().ContainSingle().Which.Unknown.Should().Equal("channels");
        offer.Targets[0].Video!.Unknown.Should().BeEquivalentTo("range", "frame_rate");
    }

    [Fact]
    public void Build_NoFactsAndNoMaster_GivesNoOffer()
    {
        OfferSource unread = MakeEncodedFilm(Hdr10Facts) with { Videos = [], Sounds = [] };

        Build(unread).Should().BeNull();
        Build(unread with { Url = "/share/film/film.mp4" }).Should().BeNull();
    }

    [Fact]
    public void Build_PictureWithoutAKnownCodec_IsNotOffered() =>
        Build(MakeEncodedFilm(Hdr10Facts with { Codec = null })).Should().BeNull();

    [Fact]
    public void Build_SpeedNotMeasuredYet_LeavesTheChoiceToTheServerButStillOffersMusic()
    {
        OfferBuilder builder = MakeBuilder(new(new()));
        SoundFacts flac = new() { Codec = "Flac", Channels = 2 };

        builder.Build(MakeEncodedFilm(Hdr10Facts), []).Should().BeNull();
        PlaybackOffer? music = builder.Build(MakeSingleFile(FileId, facts: null, 200, flac), []);

        music!.Versions.Should().ContainSingle().Which.Video.Should().BeNull();
        music.Targets.Should().BeEmpty();
        music.NoTargetsReason.Should().BeNull();
    }

    [Theory]
    [InlineData(1001.9, 2)]
    [InlineData(1002.1, 1)]
    public void Build_SecondFile_JoinsOnlyWhenItIsAsLong(double durationSeconds, int versions)
    {
        PlaybackOffer? offer = Build(
            MakeEncodedFilm(Hdr10Facts),
            MakeSingleFile(OtherFileId, Hdr10Facts, durationSeconds)
        );

        offer!.Versions.Should().HaveCount(versions);
        offer.Files?.Should().ContainSingle().Which.FileId.Should().Be(OtherFileId);
        (offer.Files is null).Should().Be(versions == 1);
        offer.Versions[0].FileId.Should().BeNull();
        offer.Versions[^1].FileId.Should().Be(versions == 1 ? null : OtherFileId);
    }

    [Fact]
    public void Build_OfferId_ChangesWithTheFilesAndNotWithTheSpeedOfTheMachine()
    {
        OfferSource film = MakeEncodedFilm(Hdr10Facts);
        SpeedIndex slower = new(
            new() { [new(VideoCodecType.H264, "libx264", 1280, null)] = new(40, 1.6, default) }
        );
        string offerId = Build(film)!.OfferId;

        MakeBuilder(slower).Build(film, [])!.OfferId.Should().Be(offerId);
        Build(MakeEncodedFilm(Hdr10Facts with { Range = "hdr10plus" }))!
            .OfferId.Should()
            .NotBe(offerId);
    }
}
