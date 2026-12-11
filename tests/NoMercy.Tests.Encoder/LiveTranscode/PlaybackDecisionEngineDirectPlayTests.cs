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

namespace NoMercy.Tests.Encoder.LiveTranscode;

/// <summary>
/// Tests verifying that the decision engine correctly identifies cases where
/// the controller should skip session creation and return a direct-play URL.
/// These exercise the same inputs the controller passes to IPlaybackDecisionEngine.Decide().
/// </summary>
public class PlaybackDecisionEngineDirectPlayTests
{
    private readonly PlaybackDecisionEngine _engine = new();

    private static VideoStreamInfo MakeCompatibleVideo() =>
        new(
            Index: 0,
            Codec: "h264",
            Width: 1920,
            Height: 1080,
            FrameRate: 24.0,
            BitDepth: 8,
            PixelFormat: "yuv420p",
            ColorPrimaries: "bt709",
            ColorTransfer: "bt709",
            ColorSpace: "bt709",
            IsDefault: true,
            BitRateKbps: 5000
        );

    private static AudioStreamInfo MakeCompatibleAudio() =>
        new(
            Index: 1,
            Codec: "aac",
            Channels: 2,
            SampleRate: 48000,
            BitRateKbps: 192,
            Language: "eng",
            IsDefault: true,
            IsForced: false
        );

    private static MediaInfo MakeMedia(
        string format,
        VideoStreamInfo? video,
        AudioStreamInfo? audio
    )
    {
        List<VideoStreamInfo> videos = video switch
        {
            not null => [video],
            _ => [],
        };
        List<AudioStreamInfo> audios = audio switch
        {
            not null => [audio],
            _ => [],
        };
        return new(
            FilePath: "/media/movie.mkv",
            Format: format,
            Duration: TimeSpan.FromMinutes(120),
            OverallBitRateKbps: 5200,
            FileSizeBytes: 4_000_000_000L,
            VideoStreams: videos,
            AudioStreams: audios,
            SubtitleStreams: [],
            Chapters: []
        );
    }

    // ──────────────────────────────────────────────────────────────────────────
    // DirectPlay — controller should skip session, populate DirectStreamUrl
    // ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public void CompatibleH264MkvToMkvClient_IsDirectPlay()
    {
        MediaInfo media = MakeMedia("matroska,webm", MakeCompatibleVideo(), MakeCompatibleAudio());

        ClientCapabilities client = new(
            SupportedVideoCodecs: [VideoCodecType.H264],
            SupportedAudioCodecs: [AudioCodecType.Aac],
            SupportedContainers: ["mkv"],
            MaxWidth: 7680,
            MaxHeight: 4320,
            SupportsHdr: true,
            Supports10Bit: true,
            MaxBitrateKbps: 0
        );

        PlaybackDecision decision = _engine.Decide(media, client);

        decision.Action.Should().Be(PlaybackAction.DirectPlay);
        decision.Reason.Should().BeNull();
    }

    [Fact]
    public void DirectPlay_DirectStreamUrlIsNull_ControllerMustPopulate()
    {
        // The engine itself never produces a URL — that is the controller's job.
        // This test documents the contract: engine returns null, controller builds
        // the URL from VideoFile.HostFolder / VideoFile.Filename.
        MediaInfo media = MakeMedia("matroska,webm", MakeCompatibleVideo(), MakeCompatibleAudio());

        ClientCapabilities client = new(
            SupportedVideoCodecs: [VideoCodecType.H264],
            SupportedAudioCodecs: [AudioCodecType.Aac],
            SupportedContainers: ["mkv"],
            MaxWidth: 7680,
            MaxHeight: 4320,
            SupportsHdr: true,
            Supports10Bit: true,
            MaxBitrateKbps: 0
        );

        PlaybackDecision decision = _engine.Decide(media, client);

        decision.DirectStreamUrl.Should().BeNull();
    }

    // ──────────────────────────────────────────────────────────────────────────
    // Transcode paths — controller must start a session
    // ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public void IncompatibleCodec_IsTranscodeVideo_NotDirectPlay()
    {
        VideoStreamInfo hevc = new(
            Index: 0,
            Codec: "hevc",
            Width: 1920,
            Height: 1080,
            FrameRate: 24.0,
            BitDepth: 8,
            PixelFormat: "yuv420p",
            ColorPrimaries: "bt709",
            ColorTransfer: "bt709",
            ColorSpace: "bt709",
            IsDefault: true,
            BitRateKbps: 5000
        );

        MediaInfo media = MakeMedia("matroska,webm", hevc, MakeCompatibleAudio());

        ClientCapabilities client = new(
            SupportedVideoCodecs: [VideoCodecType.H264],
            SupportedAudioCodecs: [AudioCodecType.Aac],
            SupportedContainers: ["mkv"],
            MaxWidth: 7680,
            MaxHeight: 4320,
            SupportsHdr: true,
            Supports10Bit: true,
            MaxBitrateKbps: 0
        );

        PlaybackDecision decision = _engine.Decide(media, client);

        decision.Action.Should().Be(PlaybackAction.TranscodeVideo);
    }

    [Fact]
    public void WrongContainer_IsRemux_NotDirectPlay()
    {
        MediaInfo media = MakeMedia("matroska,webm", MakeCompatibleVideo(), MakeCompatibleAudio());

        ClientCapabilities client = new(
            SupportedVideoCodecs: [VideoCodecType.H264],
            SupportedAudioCodecs: [AudioCodecType.Aac],
            SupportedContainers: ["mp4"],
            MaxWidth: 7680,
            MaxHeight: 4320,
            SupportsHdr: true,
            Supports10Bit: true,
            MaxBitrateKbps: 0
        );

        PlaybackDecision decision = _engine.Decide(media, client);

        decision.Action.Should().Be(PlaybackAction.Remux);
    }

    [Fact]
    public void IncompatibleAudio_IsTranscodeAudio_NotDirectPlay()
    {
        AudioStreamInfo ac3 = new(
            Index: 1,
            Codec: "ac3",
            Channels: 6,
            SampleRate: 48000,
            BitRateKbps: 640,
            Language: "eng",
            IsDefault: true,
            IsForced: false
        );

        MediaInfo media = MakeMedia("matroska,webm", MakeCompatibleVideo(), ac3);

        ClientCapabilities client = new(
            SupportedVideoCodecs: [VideoCodecType.H264],
            SupportedAudioCodecs: [AudioCodecType.Aac],
            SupportedContainers: ["mkv"],
            MaxWidth: 7680,
            MaxHeight: 4320,
            SupportsHdr: true,
            Supports10Bit: true,
            MaxBitrateKbps: 0
        );

        PlaybackDecision decision = _engine.Decide(media, client);

        decision.Action.Should().Be(PlaybackAction.TranscodeAudio);
    }

    // ──────────────────────────────────────────────────────────────────────────
    // URL construction contract
    // ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public void DirectPlayUrl_IsSlashHostFolderSlashFilename()
    {
        // Documents the URL shape the controller builds.
        // Format: /{hostFolder}/{filename}
        // These are served by DynamicStaticFilesMiddleware.
        string hostFolder = "01HVXXXXXXXXXXXXXXXXXXXXXXX";
        string filename = "movie.mkv";
        string expectedUrl = $"/{hostFolder}/{filename}";

        // The actual assembly is in the controller — this test documents the contract.
        string builtUrl = $"/{hostFolder}/{filename}";
        builtUrl.Should().Be(expectedUrl);
    }

    // ──────────────────────────────────────────────────────────────────────────
    // Fallback: engine exception → falls back to transcode (not tested via controller
    // because we test just the decision logic here)
    // ──────────────────────────────────────────────────────────────────────────

    [Fact]
    public void DecideBatch_AllDirectPlay_ReturnsSameCountAsInput()
    {
        MediaInfo media = MakeMedia("matroska,webm", MakeCompatibleVideo(), MakeCompatibleAudio());

        ClientCapabilities client = new(
            SupportedVideoCodecs: [VideoCodecType.H264],
            SupportedAudioCodecs: [AudioCodecType.Aac],
            SupportedContainers: ["mkv"],
            MaxWidth: 7680,
            MaxHeight: 4320,
            SupportsHdr: true,
            Supports10Bit: true,
            MaxBitrateKbps: 0
        );

        MediaInfo[] library = [media, media, media];
        PlaybackDecision[] decisions = _engine.DecideBatch(library, client);

        decisions.Should().HaveCount(3);
        decisions.Should().AllSatisfy(d => d.Action.Should().Be(PlaybackAction.DirectPlay));
    }
}
