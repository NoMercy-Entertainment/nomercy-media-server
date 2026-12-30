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
using NoMercy.Encoder.Codecs;
using NoMercy.Encoder.LiveTranscode;
using NoMercy.Encoder.LiveTranscode.Offers;

namespace NoMercy.Tests.Encoder.LiveTranscode;

/// <summary>A target in fMP4 can hold AV1, 10-bit and HDR; a target in .ts is made with the command of today.</summary>
public class FragmentedTargetTests
{
    internal static readonly MediaInfo HdrFilm = MakeFilm("hevc", 10, "bt2020", "smpte2084");
    internal static readonly MediaInfo PlainFilm = MakeFilm("h264", 8, "bt709", "bt709");

    [Fact]
    public void Build_HevcInHdr10_KeepsTheRangeInFragments()
    {
        OfferTarget target = MakeTarget(VideoCodecType.H265, "libx265", "hdr10");

        string[] arguments = LiveFfmpegArgumentBuilder.Build(MakeInput(target, HdrFilm));

        arguments.Should().ContainInConsecutiveOrder("-profile:v", "main10");
        arguments.Should().ContainInConsecutiveOrder("-tag:v", "hvc1");
        arguments.Should().ContainInConsecutiveOrder("-hls_segment_type", "fmp4");
        arguments
            .Should()
            .ContainInConsecutiveOrder("-hls_segment_options", "movflags=+frag_discont");
        string filters = arguments[Array.IndexOf(arguments, "-vf") + 1];
        filters
            .Should()
            .EndWith(
                "format=yuv420p10le,setparams=color_primaries=bt2020:color_trc=smpte2084:colorspace=bt2020nc"
            )
            .And.NotContain("tonemap");
        arguments.Should().Contain(argument => argument.EndsWith("seg_%05d.m4s"));
    }

    [Fact]
    public void Build_Hlg_CarriesItsOwnTransfer()
    {
        OfferTarget target = MakeTarget(VideoCodecType.Av1, "libsvtav1", "hlg");

        string[] arguments = LiveFfmpegArgumentBuilder.Build(MakeInput(target, HdrFilm));

        string filters = arguments[Array.IndexOf(arguments, "-vf") + 1];
        filters.Should().Contain(":color_trc=arib-std-b67:");
        arguments.Should().NotContain("-tag:v");
    }

    [Theory]
    [InlineData("hls_ts")]
    [InlineData("hls_fmp4")]
    public void Build_SdrTargetOfAnHdrFilm_IsToneMappedForAnHdrScreenToo(string container)
    {
        OfferTarget target = MakeTarget(VideoCodecType.H264, "libx264", "sdr", container);
        LiveRunInput input = MakeInput(target, HdrFilm) with
        {
            Client = new ClientCapabilities(SupportsHdr: true),
        };

        string[] arguments = LiveFfmpegArgumentBuilder.Build(input);

        string filters = arguments[Array.IndexOf(arguments, "-vf") + 1];
        filters.Should().Contain("tonemap=").And.EndWith("format=yuv420p");
    }

    [Fact]
    public void Build_TargetInTransportStream_IsTheCommandWithoutAChoice()
    {
        OfferTarget target = MakeTarget(VideoCodecType.H264, "libx264", "sdr", "hls_ts");
        LiveRunInput chosen = MakeInput(target, PlainFilm);

        string[] arguments = LiveFfmpegArgumentBuilder.Build(chosen);

        arguments.Should().Equal(LiveFfmpegArgumentBuilder.Build(chosen with { Target = null }));
    }

    [Fact]
    public void Build_SoundBesideAFragmentedPicture_IsFragmentedToo()
    {
        OfferTarget target = MakeTarget(VideoCodecType.Av1, "libsvtav1", "hdr10");
        LiveRunInput input = MakeInput(target, HdrFilm) with { AudioRenditionOnly = true };

        string[] arguments = LiveFfmpegArgumentBuilder.Build(input);

        arguments.Should().ContainInConsecutiveOrder("-hls_segment_type", "fmp4");
        arguments.Should().NotContain("-vf");
    }

    [Theory]
    [InlineData("aac", "copy")]
    [InlineData("ac3", "copy")]
    [InlineData("eac3", "copy")]
    [InlineData("dts", "aac")]
    [InlineData("truehd", "aac")]
    public void Build_OwnSoundOfTheFilm_IsCopiedWhenItFitsInFragments(
        string filmCodec,
        string soundEncoder
    )
    {
        LiveRunInput input = MakeInput(
            MakeTarget(VideoCodecType.H265, "libx265", "hdr10") with
            {
                SoundAction = OfferTarget.Copy,
            },
            WithSound(HdrFilm, "opus", filmCodec)
        ) with
        {
            AudioRenditionOnly = true,
            AudioStreamIndex = 1,
        };

        string[] arguments = LiveFfmpegArgumentBuilder.Build(input);

        arguments.Should().ContainInConsecutiveOrder("-map", "0:a:1?");
        arguments.Should().ContainInConsecutiveOrder("-c:a", soundEncoder);
        arguments.Contains("-b:a").Should().Be(soundEncoder == "aac");
    }

    [Theory]
    [InlineData("hls_ts", VideoCodecType.Av1, "libsvtav1")]
    [InlineData("hls_fmp4", VideoCodecType.H265, "hevc_videotoolbox")]
    public void Build_WhatCannotBeMade_IsAnErrorAndNeverAnotherPicture(
        string container,
        VideoCodecType codec,
        string encoder
    )
    {
        OfferTarget target = MakeTarget(codec, encoder, "hdr10", container);

        Func<string[]> build = () => LiveFfmpegArgumentBuilder.Build(MakeInput(target, HdrFilm));

        build.Should().Throw<NotSupportedException>();
    }

    internal static LiveRunInput MakeInput(OfferTarget target, MediaInfo film) =>
        new(
            InputPath: film.FilePath,
            OutputDirectory: "/made-up/live",
            StartPosition: TimeSpan.Zero,
            Quality: target.Quality,
            SegmentDurationSeconds: 6,
            SourceInfo: film,
            Target: target
        );

    internal static OfferTarget MakeTarget(
        VideoCodecType codec,
        string encoder,
        string range,
        string container = "hls_fmp4"
    ) =>
        new()
        {
            Id = $"t:{codec}:360p:{range}",
            Container = container,
            VideoAction = OfferTarget.Encode,
            SoundAction = OfferTarget.Encode,
            Video = new()
            {
                Codec = codec.ToString(),
                Width = 640,
                Height = 360,
                FrameRate = 24,
                BitDepth = range == "sdr" ? 8 : 10,
                Range = range,
            },
            Sound = [],
            Quality = new(
                Id: "360p",
                Label: "360p",
                Width: 640,
                Height: 360,
                Codec: codec,
                BitrateKbps: 800,
                Encoder: encoder,
                IsHardwareAccelerated: false,
                ExpectedSpeed: 2,
                CanRealtime: true
            ),
        };

    internal static MediaInfo WithSound(MediaInfo film, params string[] codecs) =>
        film with
        {
            AudioStreams =
            [
                .. codecs.Select(
                    (codec, index) =>
                        new AudioStreamInfo(
                            Index: index + 1,
                            Codec: codec,
                            Channels: 2,
                            SampleRate: 48000,
                            BitRateKbps: 192,
                            Language: "eng",
                            IsDefault: index == 0,
                            IsForced: false
                        )
                ),
            ],
        };

    private static MediaInfo MakeFilm(
        string codec,
        int bitDepth,
        string primaries,
        string transfer
    ) =>
        new(
            FilePath: "/made-up/Film.mkv",
            Format: "matroska,webm",
            Duration: TimeSpan.FromSeconds(14),
            OverallBitRateKbps: 8000,
            FileSizeBytes: 14_000_000,
            VideoStreams:
            [
                new(
                    Index: 0,
                    Codec: codec,
                    Width: 640,
                    Height: 360,
                    FrameRate: 24,
                    BitDepth: bitDepth,
                    PixelFormat: bitDepth == 10 ? "yuv420p10le" : "yuv420p",
                    ColorPrimaries: primaries,
                    ColorTransfer: transfer,
                    ColorSpace: null,
                    IsDefault: true,
                    BitRateKbps: 7000
                ),
            ],
            AudioStreams: [],
            SubtitleStreams: [],
            Chapters: []
        );
}
