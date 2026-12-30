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

using Moq;
using Newtonsoft.Json;
using NoMercy.Encoder.Codecs;
using NoMercy.Encoder.Hardware;
using NoMercy.Encoder.LiveTranscode;
using NoMercy.Encoder.LiveTranscode.Offers;
using NoMercy.Tests.Common.Contracts.Handshake;

namespace NoMercy.Tests.Encoder.LiveTranscode.Offers;

/// <summary>Which targets in fMP4 pieces the offer names: AV1, HEVC in 10-bit and HDR.</summary>
public class FragmentedOfferTests
{
    private static readonly SpeedMeasurement InTime = new(50, 2.1, DateTime.UnixEpoch);
    private static readonly SpeedMeasurement TooSlow = new(28, 1.19, DateTime.UnixEpoch);

    private static readonly Dictionary<SpeedKey, SpeedMeasurement> EightBitSpeeds = new()
    {
        [new(VideoCodecType.H264, "libx264", 1280, null)] = InTime,
        [new(VideoCodecType.H265, "libx265", 1280, null)] = InTime,
        [new(VideoCodecType.Av1, "libsvtav1", 1280, null)] = InTime,
    };

    private static readonly SpeedIndex OnlyEightBit = new(EightBitSpeeds);

    private static readonly SpeedIndex BothDepths = new(
        new(EightBitSpeeds)
        {
            [new(VideoCodecType.H265, "libx265", 1920, null, 10)] = TooSlow,
            [new(VideoCodecType.H265, "libx265", 1280, null, 10)] = InTime,
            [new(VideoCodecType.Av1, "libsvtav1", 1920, null, 10)] = TooSlow,
            [new(VideoCodecType.Av1, "libsvtav1", 1280, null, 10)] = InTime,
        }
    );

    private static readonly string[] EightBitIds = ["t:H264:720p", "t:H265:720p", "t:Av1:720p"];

    private static List<OfferTarget> Build(
        SpeedIndex speeds,
        OfferVideo picture,
        bool usesOwnSound = false,
        params string[] soundCodecs
    )
    {
        HardwareCapabilities hardware = new(Gpus: [], CpuCores: 8);
        Mock<ISpeedIndexProvider> provider = new();
        provider.Setup(speed => speed.Current).Returns(speeds);
        OfferTargetBuilder builder = new(
            new LiveQualitySelector(new CodecResolver(new()), hardware),
            provider.Object,
            new ResourceBudget(hardware.Gpus, hardware.CpuCores)
        );
        OfferVersion version = new()
        {
            Id = "v:film",
            Url = "/share/film/film.mkv",
            Container = "mkv",
            Video = picture,
            Sound =
            [
                .. soundCodecs.Select(codec => new OfferSound { Codec = codec, Channels = 6 }),
            ],
        };
        return builder.Build(version, usesOwnSound);
    }

    private static OfferVideo MakePicture(
        string? range,
        int bitDepth = 10,
        string? hdrVersion = null
    ) =>
        new()
        {
            Codec = "H265",
            Width = 3840,
            Height = 2160,
            FrameRate = 23.976,
            BitDepth = bitDepth,
            Range = range,
            HdrVersion = hdrVersion,
        };

    [Theory]
    [InlineData("hdr10", null, "hdr10")]
    [InlineData("hdr10plus", null, "hdr10")]
    [InlineData("dolbyvision", "8.1", "hdr10")]
    [InlineData("hlg", null, "hlg")]
    [InlineData("dolbyvision", "8.4", "hlg")]
    public void Build_HdrSource_NamesItsRangeInHevcAndAv1(
        string range,
        string? hdrVersion,
        string expectedRange
    )
    {
        List<OfferTarget> targets = Build(
            BothDepths,
            MakePicture(range, hdrVersion: hdrVersion),
            usesOwnSound: false,
            "Aac"
        );

        targets
            .Select(target => target.Id)
            .Should()
            .Equal([.. EightBitIds, $"t:H265:720p:{expectedRange}", $"t:Av1:720p:{expectedRange}"]);
        targets
            .Select(target => (target.Container, target.Video?.BitDepth, target.Video?.Range))
            .Should()
            .Equal(
                ("hls_ts", 8, "sdr"),
                ("hls_ts", 8, "sdr"),
                ("hls_fmp4", 8, "sdr"),
                ("hls_fmp4", 10, expectedRange),
                ("hls_fmp4", 10, expectedRange)
            );
        targets.Should().OnlyContain(target => target.Slow == null && target.Quality.CanRealtime);
    }

    [Theory]
    [InlineData("sdr", 8, null)]
    [InlineData("dolbyvision", 10, "8.2")]
    [InlineData("dolbyvision", 10, "7")]
    [InlineData(null, 10, null)]
    public void Build_SourceWithoutAKnownHdrPicture_NamesNoTenBitTarget(
        string? range,
        int bitDepth,
        string? hdrVersion
    ) =>
        Build(BothDepths, MakePicture(range, bitDepth, hdrVersion))
            .Select(target => target.Id)
            .Should()
            .Equal(EightBitIds);

    [Fact]
    public void Build_TenBitSdrSource_NamesTenBitInSdr()
    {
        List<OfferTarget> targets = Build(BothDepths, MakePicture("sdr"));

        targets
            .Skip(EightBitIds.Length)
            .Select(target => (target.Id, target.Container, target.Video?.Range))
            .Should()
            .Equal(
                ("t:H265:720p:10bit", "hls_fmp4", "sdr"),
                ("t:Av1:720p:10bit", "hls_fmp4", "sdr")
            );
    }

    [Fact]
    public void Build_OnlyMeasuredInEightBit_NamesNoTenBitTarget() =>
        Build(OnlyEightBit, MakePicture("hdr10"))
            .Select(target => target.Id)
            .Should()
            .Equal(EightBitIds);

    [Theory]
    [InlineData("copy", "Eac3", "Aac")]
    [InlineData("encode", "Eac3", "Mp3")]
    public void Build_OwnSoundOfTheFilm_IsOnlyKeptWhenFragmentsCanHoldEveryTrack(
        string expectedAction,
        params string[] soundCodecs
    )
    {
        List<OfferTarget> targets = Build(
            BothDepths,
            MakePicture("hdr10"),
            usesOwnSound: true,
            soundCodecs
        );

        targets[0].SoundAction.Should().Be("copy");
        // The made-AAC sibling of a refusable sound has its own id; the target beside it is the named one.
        OfferTarget lightest = targets.Last(target => !target.Id.EndsWith(":aac"));
        lightest.SoundAction.Should().Be(expectedAction);
        lightest
            .Sound.Select(sound => sound.Codec)
            .Should()
            .Equal(expectedAction == "copy" ? soundCodecs : ["Aac", "Aac"]);
    }

    [Fact]
    public void Build_EveryNamedTarget_CanBeWrittenByTheLiveEncoder()
    {
        List<OfferTarget> targets = Build(
            BothDepths,
            MakePicture("hdr10"),
            usesOwnSound: false,
            "Aac"
        );

        foreach (OfferTarget target in targets)
        {
            LivePieceFormat.Find(target).Should().NotBeNull(target.Id);
            LivePictureFormat
                .Of(target)
                .FiltersFor(target.Quality.Encoder)
                .Should()
                .Contain(target.Video?.BitDepth == 10 ? "yuv420p10le" : "yuv420p", target.Id);
        }
        PlaybackOffer offer = new()
        {
            OfferId = "0123456789abcdef",
            FileId = "01JGFILE000000000000000001",
            Versions = [],
            Targets = targets,
        };
        HandshakeContract
            .FindOfferErrors(JsonConvert.SerializeObject(offer))
            .Where(error => error.Contains("targets"))
            .Should()
            .BeEmpty();
    }
}
