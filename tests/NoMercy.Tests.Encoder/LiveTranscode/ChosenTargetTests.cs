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

using NoMercy.Encoder.Codecs;
using NoMercy.Encoder.LiveTranscode;
using NoMercy.Encoder.LiveTranscode.Offers;
using NoMercy.Tests.Common.Contracts.Handshake;

namespace NoMercy.Tests.Encoder.LiveTranscode;

/// <summary>The target of the player decides the command, whatever the stored abilities of the device say.</summary>
public class ChosenTargetTests
{
    private static readonly LiveQuality Quality = new(
        Id: "720p",
        Label: "720p",
        Width: 1280,
        Height: 720,
        Codec: VideoCodecType.H264,
        BitrateKbps: 3000,
        Encoder: "libx264",
        IsHardwareAccelerated: false,
        ExpectedSpeed: 2,
        CanRealtime: true
    );

    internal static OfferTarget Make(
        LiveQuality quality,
        string videoAction = OfferTarget.Encode,
        string soundAction = OfferTarget.Encode
    ) =>
        new()
        {
            Id = $"t:{quality.Codec}:{quality.Id}",
            Container = "hls_ts",
            VideoAction = videoAction,
            SoundAction = soundAction,
            Sound = [],
            Quality = quality,
        };

    [Theory]
    [InlineData(OfferTarget.Copy, OfferTarget.Copy, "copy", "copy")]
    [InlineData(OfferTarget.Copy, OfferTarget.Encode, "copy", "aac")]
    [InlineData(OfferTarget.Encode, OfferTarget.Copy, "libx264", "copy")]
    [InlineData(OfferTarget.Encode, OfferTarget.Encode, "libx264", "aac")]
    public void Build_CopiesExactlyWhatTheTargetCopies(
        string videoAction,
        string soundAction,
        string videoEncoder,
        string soundEncoder
    )
    {
        LiveRunInput input = new(
            InputPath: "/made-up/Film.mkv",
            OutputDirectory: "/made-up/live",
            StartPosition: TimeSpan.Zero,
            Quality: Quality,
            SegmentDurationSeconds: 6,
            Target: Make(Quality, videoAction, soundAction)
        );

        string[] arguments = LiveFfmpegArgumentBuilder.Build(input);

        arguments.Should().ContainInConsecutiveOrder("-c:v", videoEncoder);
        arguments.Should().ContainInConsecutiveOrder("-c:a", soundEncoder);
    }

    [Fact]
    public void HandshakeCodes_AreTheWordsOfTheContract()
    {
        HandshakeCodes.Reasons.Should().BeEquivalentTo(HandshakeContract.ReadWords("reason_code"));
        HandshakeContract
            .ReadWords("part")
            .Should()
            .OnlyContain(part => HandshakeCodes.KnownPart(part) == part);
    }

    [Theory]
    [InlineData("frame_rate", "frame_rate")]
    [InlineData("Frame rate", null)]
    [InlineData("frame_rate\n", null)]
    [InlineData("frame\nfake log line", null)]
    [InlineData(null, null)]
    public void KnownProperty_KeepsOnlyWhatCanBeAName(string? property, string? expected) =>
        HandshakeCodes.KnownProperty(property).Should().Be(expected);
}
