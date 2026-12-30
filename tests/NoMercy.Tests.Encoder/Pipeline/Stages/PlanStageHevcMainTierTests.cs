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

using FluentAssertions;
using NoMercy.Encoder.Analysis;
using NoMercy.Encoder.Codecs;
using NoMercy.Encoder.Output;
using NoMercy.Encoder.Pipeline;
using NoMercy.Encoder.Pipeline.Stages;
using NoMercy.Encoder.Profiles;

namespace NoMercy.Tests.Encoder.Pipeline.Stages;

/// <summary>Many devices claim only the HEVC Main tier, so a 4K encode must stay in it.</summary>
public class PlanStageHevcMainTierTests
{
    [Fact]
    public async Task Premium2160p_Software_AsksForMainTierAtTheSamePeakAndQuality()
    {
        VideoOutputPlan picture = await RungAsync(Premium(), "libx265", 3840);

        picture.EncoderName.Should().Be("libx265");
        picture.ExtraFlags.Should().Contain("-x265-params", "high-tier=0");
        picture.ExtraFlags.Should().Contain("-maxrate", "25000k");
        // Level 5.1 Main holds 40 000 kbit; a larger buffer would give level 5.2.
        picture.ExtraFlags.Should().Contain("-bufsize", "40000k");
        picture
            .Crf.Should()
            .Be(CodecTunings.For(VideoCodecType.H265, EncodingQuality.Streaming).Crf);
    }

    [Theory]
    [InlineData("hevc_nvenc", "-tier")]
    [InlineData("hevc_qsv", "-tier")]
    [InlineData("hevc_vaapi", "-tier")]
    [InlineData("hevc_amf", "-profile_tier")]
    public async Task Premium2160p_Hardware_AsksForMainTier(string encoder, string flag)
    {
        VideoOutputPlan picture = await RungAsync(Premium(), encoder, 3840);

        picture.ExtraFlags.Should().Contain(flag, "main");
        picture.ExtraFlags.Should().Contain("-maxrate", "25000k");
    }

    [Fact]
    public async Task Premium1080p_KeepsItsArguments()
    {
        VideoOutputPlan picture = await RungAsync(Premium(), "libx265", 1920);

        picture.ExtraFlags.Should().NotContainKey("-x265-params");
        picture.ExtraFlags.Should().Contain("-bufsize", "12000k");
    }

    [Fact]
    public async Task PeakAboveTheMainTier_KeepsItsArguments()
    {
        EncodingProfile preset = Premium();
        EncodingProfile heavy = preset with
        {
            Ladder = null,
            Video = preset.Video! with { Width = 3840, Height = 2160, BitrateKbps = 45_000 },
        };

        VideoOutputPlan picture = await RungAsync(heavy, "libx265", 3840);

        picture.ExtraFlags.Should().NotContainKey("-x265-params");
        picture.ExtraFlags.Should().Contain("-maxrate", "45000k");
        picture.ExtraFlags.Should().Contain("-bufsize", "90000k");
    }

    private static EncodingProfile Premium() =>
        BuiltinPresets.All().Single(preset => preset.Name == "HEVC Streaming (Premium)");

    // An H.264 source: an HEVC one is copied into the top rung and never encoded.
    private static MediaInfo Source()
    {
        MediaInfo media = PlanStageBuiltinPresetMatrixTests.RichSource();

        return media with
        {
            VideoStreams = [media.VideoStreams[0] with { Codec = "h264" }],
        };
    }

    private static async Task<VideoOutputPlan> RungAsync(
        EncodingProfile profile,
        string hevcEncoder,
        int width
    )
    {
        StageResult result = await PlanStageBuiltinPresetMatrixTests
            .BuildStage(hevcEncoder)
            .ExecuteAsync(
                new ValidateInput(Source(), profile),
                EncodingContext.Create(),
                CancellationToken.None
            );

        ExecutionPlan plan = ((StageSuccess<ExecutionPlan>)result).Value;

        return plan.OutputPlan.VideoOutputs.First(video => video.Width == width);
    }
}
