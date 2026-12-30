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

using System.Globalization;
using NoMercy.Encoder.Analysis;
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

    // A master playlist gives ffmpeg one video stream for each of its pictures.
    [Theory]
    [InlineData("H264", 1920, "0:v:0")]
    [InlineData("H265", 3840, "0:v:1")]
    public void Build_PictureCopyFromAMaster_MapsTheStreamOfThatPicture(
        string codec,
        int width,
        string expectedMap
    )
    {
        LiveQuality picture = Quality with
        {
            Codec = Enum.Parse<VideoCodecType>(codec),
            Width = width,
            Height = width * 9 / 16,
        };
        LiveRunInput input = new(
            InputPath: "/made-up/Film.m3u8",
            OutputDirectory: "/made-up/live",
            StartPosition: TimeSpan.Zero,
            Quality: picture,
            SegmentDurationSeconds: 6,
            SourceInfo: MakeSource(
                MakeStream(0, "h264", 1920, 1080),
                MakeStream(1, "hevc", 3840, 2160)
            ),
            Target: Make(picture, OfferTarget.Copy)
        );

        string[] arguments = LiveFfmpegArgumentBuilder.Build(input);

        arguments.Should().ContainInConsecutiveOrder("-map", expectedMap);
    }

    private static MediaInfo MakeSource(params VideoStreamInfo[] streams) =>
        new("/made-up/Film.m3u8", "hls", TimeSpan.FromHours(1), 0, 0, streams, [], [], []);

    private static VideoStreamInfo MakeStream(int index, string codec, int width, int height) =>
        new(index, codec, width, height, 24, 8, "yuv420p", null, null, null, index == 0, 0);

    [Theory]
    [InlineData(1, 1, 1, "64k")]
    [InlineData(2, 2, 2, "128k")]
    [InlineData(6, 6, 6, "384k")]
    [InlineData(6, 8, 6, "384k")]
    // The offer does not know the count of an Atmos track.
    [InlineData(null, 6, 6, "384k")]
    public void Build_MadeSound_KeepsSurroundUpToSixChannelsAt64KbpsEach(
        int? namedChannels,
        int sourceChannels,
        int expectedChannels,
        string expectedBitrate
    )
    {
        OfferTarget target = Make(Quality) with
        {
            Sound = [new() { Codec = "Aac", Channels = namedChannels }],
        };
        LiveRunInput input = new(
            InputPath: "/made-up/Film.mkv",
            OutputDirectory: "/made-up/live",
            StartPosition: TimeSpan.Zero,
            Quality: Quality,
            SegmentDurationSeconds: 6,
            Client: target.ToCapabilities(),
            SourceInfo: LiveFfmpegRunnerTests.MakeMediaInfo(
                isHdr: false,
                audioChannels: sourceChannels
            ),
            Target: target
        );

        LiveFfmpegArgumentBuilder
            .Build(input)
            .Should()
            .ContainInConsecutiveOrder(
                "-b:a",
                expectedBitrate,
                "-ac",
                expectedChannels.ToString(CultureInfo.InvariantCulture)
            );
    }

    [Fact]
    public void Build_SurroundWithoutAChoice_KeepsTheBitrateOfBefore()
    {
        LiveRunInput input = new(
            InputPath: "/made-up/Film.mkv",
            OutputDirectory: "/made-up/live",
            StartPosition: TimeSpan.Zero,
            Quality: Quality,
            SegmentDurationSeconds: 6,
            Client: new(MaxAudioChannels: 6),
            SourceInfo: LiveFfmpegRunnerTests.MakeMediaInfo(isHdr: false, audioChannels: 6)
        );

        LiveFfmpegArgumentBuilder
            .Build(input)
            .Should()
            .ContainInConsecutiveOrder("-b:a", "128k", "-ac", "6");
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
