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
using NoMercy.Encoder.Hardware;
using NoMercyQueue.Core.Resources;

namespace NoMercy.Encoder.LiveTranscode.Offers;

/// <summary>Lists what the live transcode really makes of a picture: what keeps up with playback, else the lightest.</summary>
public sealed class OfferTargetBuilder(
    ILiveQualitySelector qualitySelector,
    ISpeedIndexProvider speedIndexProvider,
    IResourceBudget budget
)
{
    private const string Container = "hls_ts";
    private const string DolbyVision = "dolbyvision";
    private const string DolbyVisionWithoutBase = "5";
    private const string SoundCodec = "Aac";
    private const int OutputBitDepth = 8;
    private const int SoundKbps = 128;
    private const int MaxSoundChannels = 2;

    private static readonly VideoCodecType[] Codecs = [VideoCodecType.H264, VideoCodecType.H265];

    /// <summary>False until the speed of this machine was measured: then nothing can be said about targets.</summary>
    public bool CanTell => speedIndexProvider.Current.Measurements.Count > 0;

    /// <param name="picture">The version with the largest picture of the file.</param>
    /// <param name="usesOwnSound">True when the player keeps the sound playlists of the file.</param>
    public List<OfferTarget> Build(OfferVersion picture, bool usesOwnSound)
    {
        // Without a base picture the colors cannot be turned into SDR by the command of today.
        if (
            picture.Video is not { } source
            || source is { Range: DolbyVision, HdrVersion: DolbyVisionWithoutBase }
        )
            return [];

        List<OfferSound> sound = usesOwnSound
            ? picture.Sound
            : [.. picture.Sound.Select(EncodeSound)];
        int? soundKbps = usesOwnSound ? LargestKbps(sound) : SoundKbps;
        return
        [
            .. FindQualities(source)
                .Select(quality => new OfferTarget
                {
                    Id = $"t:{quality.Codec}:{quality.Id}",
                    Container = Container,
                    BitrateKbps =
                        sound.Count == 0 ? quality.BitrateKbps : quality.BitrateKbps + soundKbps,
                    VideoAction = OfferTarget.Encode,
                    SoundAction = usesOwnSound ? OfferTarget.Copy : OfferTarget.Encode,
                    Slow = quality.CanRealtime ? null : true,
                    Video = EncodeVideo(source, quality),
                    Sound = sound,
                    Quality = quality,
                }),
        ];
    }

    // A machine that keeps up with nothing still plays slowly today; a refusal would take that away.
    private List<LiveQuality> FindQualities(OfferVideo source)
    {
        MediaInfo input = Describe(source);
        SpeedIndex speeds = speedIndexProvider.Current;
        List<LiveQuality> inTime =
        [
            .. Codecs.SelectMany(codec =>
                qualitySelector
                    .GetAvailableQualities(input, MakeClient(codec), speeds, budget)
                    .Where(quality => quality.CanRealtime && quality.Codec == codec)
            ),
        ];
        return inTime.Count > 0
            ? inTime
            : [qualitySelector.SelectOptimal(input, MakeClient(Codecs[0]), speeds, budget)];
    }

    private static ClientCapabilities MakeClient(VideoCodecType codec) =>
        new(SupportedVideoCodecs: [codec]);

    private static MediaInfo Describe(OfferVideo source) =>
        new(
            FilePath: "",
            Format: "",
            Duration: TimeSpan.Zero,
            OverallBitRateKbps: 0,
            FileSizeBytes: 0,
            VideoStreams:
            [
                new(
                    Index: 0,
                    Codec: source.Codec,
                    Width: source.Width,
                    Height: source.Height,
                    FrameRate: source.FrameRate ?? 0,
                    BitDepth: source.BitDepth ?? OutputBitDepth,
                    PixelFormat: "",
                    ColorPrimaries: null,
                    ColorTransfer: null,
                    ColorSpace: null,
                    IsDefault: true,
                    BitRateKbps: 0
                ),
            ],
            AudioStreams: [],
            SubtitleStreams: [],
            Chapters: []
        );

    // The same sum as the scale filter of LiveFfmpegArgumentBuilder.
    private static OfferVideo EncodeVideo(OfferVideo source, LiveQuality quality)
    {
        double shape = Convert.ToDouble(source.Width) / source.Height;
        List<string> unknown = [];
        if (source.Range is null)
            unknown.Add("range");
        if (source.FrameRate is null)
            unknown.Add("frame_rate");

        return new()
        {
            Codec = quality.Codec.ToString(),
            Width = ToEven(Math.Min(quality.Width, quality.Height * shape)),
            Height = ToEven(Math.Min(quality.Height, quality.Width / shape)),
            FrameRate = source.FrameRate,
            BitrateKbps = quality.BitrateKbps,
            BitDepth = OutputBitDepth,
            Range = source.Range is null ? null : OfferTarget.StandardRange,
            Unknown = unknown.Count > 0 ? unknown : null,
        };
    }

    private static int ToEven(double pixels) =>
        2 * Convert.ToInt32(Math.Round(pixels / 2, MidpointRounding.AwayFromZero));

    private static OfferSound EncodeSound(OfferSound source) =>
        new()
        {
            Codec = SoundCodec,
            Version = "lc",
            Channels = source.Channels is { } channels
                ? Math.Min(channels, MaxSoundChannels)
                : null,
            BitrateKbps = SoundKbps,
            Language = source.Language,
            Unknown = source.Unknown,
        };

    private static int? LargestKbps(List<OfferSound> sound) =>
        sound.Exists(track => track.BitrateKbps is null)
            ? null
            : sound.Max(track => track.BitrateKbps);
}
