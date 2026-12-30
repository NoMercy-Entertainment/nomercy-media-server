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
    private const string DolbyVision = "dolbyvision";
    private const string DolbyVisionWithoutBase = "5";
    private const string DolbyVisionOnHdr10 = "8.1";
    private const string DolbyVisionOnHlg = "8.4";
    private const string Hdr10Plus = "hdr10plus";
    private const string SoundCodec = "Aac";

    private static readonly PictureKind[] StandardKinds =
    [
        new(VideoCodecType.H264),
        new(VideoCodecType.H265),
        new(VideoCodecType.Av1),
    ];

    private static readonly VideoCodecType[] TenBitCodecs =
    [
        VideoCodecType.H265,
        VideoCodecType.Av1,
    ];

    /// <param name="TenBitRange">The range a 10-bit picture keeps; null = 8-bit SDR.</param>
    private sealed record PictureKind(VideoCodecType Codec, string? TenBitRange = null)
    {
        public int BitDepth =>
            TenBitRange is null ? SpeedIndex.PlainBitDepth : SpeedIndex.TenBitDepth;

        public string Range => TenBitRange ?? OfferTarget.StandardRange;

        public string Container =>
            TenBitRange is null && Codec != VideoCodecType.Av1
                ? OfferTarget.TransportStream
                : OfferTarget.FragmentedMp4;

        public string IdOf(LiveQuality quality) =>
            TenBitRange switch
            {
                null => $"t:{Codec}:{quality.Id}",
                OfferTarget.StandardRange => $"t:{Codec}:{quality.Id}:10bit",
                _ => $"t:{Codec}:{quality.Id}:{TenBitRange}",
            };
    }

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

        // Beside fMP4 the server makes the sound again in fMP4 pieces, which hold fewer codecs than .ts.
        bool fragmentsHoldSound = picture.Sound.TrueForAll(track =>
            LivePieceFormat.FitsInFragments(track.Codec)
        );
        bool KeepsSound(PictureKind kind) =>
            usesOwnSound && (kind.Container == OfferTarget.TransportStream || fragmentsHoldSound);

        List<(PictureKind Kind, LiveQuality Quality)> found = FindQualities(source);
        List<OfferTarget> targets =
        [
            .. found.Select(one =>
                MakeTarget(picture, one.Kind, one.Quality, keepsSound: KeepsSound(one.Kind))
            ),
        ];
        // A device that refuses the sound of the file needs the same picture with made sound.
        if (OfferSoundTargets.IsRefusable(picture.Sound))
            targets.AddRange(
                found
                    .Where(one => KeepsSound(one.Kind))
                    .Select(one =>
                        MakeTarget(picture, one.Kind, one.Quality, keepsSound: false) with
                        {
                            Id = $"{one.Kind.IdOf(one.Quality)}:aac",
                        }
                    )
            );
        return targets;
    }

    private static OfferTarget MakeTarget(
        OfferVersion picture,
        PictureKind kind,
        LiveQuality quality,
        bool keepsSound
    )
    {
        List<OfferSound> sound = keepsSound
            ? picture.Sound
            : [.. picture.Sound.Select(EncodeSound)];
        int? soundKbps = LargestKbps(sound);
        return new()
        {
            Id = kind.IdOf(quality),
            Container = kind.Container,
            BitrateKbps = sound.Count == 0 ? quality.BitrateKbps : quality.BitrateKbps + soundKbps,
            VideoAction = OfferTarget.Encode,
            SoundAction = keepsSound ? OfferTarget.Copy : OfferTarget.Encode,
            Slow = quality.CanRealtime ? null : true,
            Video = picture.Video is { } source ? EncodeVideo(source, kind, quality) : null,
            Sound = sound,
            Quality = quality,
        };
    }

    // A machine that keeps up with nothing still plays slowly today; a refusal would take that away.
    private List<(PictureKind Kind, LiveQuality Quality)> FindQualities(OfferVideo source)
    {
        MediaInfo input = Describe(source);
        SpeedIndex speeds = speedIndexProvider.Current;
        List<(PictureKind Kind, LiveQuality Quality)> inTime =
        [
            .. FindKinds(source)
                .SelectMany(kind =>
                    qualitySelector
                        .GetAvailableQualities(
                            input,
                            MakeClient(kind.Codec),
                            speeds with
                            {
                                BitDepth = kind.BitDepth,
                            },
                            budget
                        )
                        .Where(quality => quality.CanRealtime && quality.Codec == kind.Codec)
                        .Select(quality => (kind, quality))
                ),
        ];
        if (inTime.Count > 0)
            return inTime;

        PictureKind lightest = StandardKinds[0];
        return
        [
            (
                lightest,
                qualitySelector.SelectOptimal(input, MakeClient(lightest.Codec), speeds, budget)
            ),
        ];
    }

    private static IEnumerable<PictureKind> FindKinds(OfferVideo source) =>
        TenBitRangeOf(source) is { } range
            ? [.. StandardKinds, .. TenBitCodecs.Select(codec => new PictureKind(codec, range))]
            : StandardKinds;

    /// <returns>The range that a 10-bit copy of this picture has, or null when that is not certain.</returns>
    private static string? TenBitRangeOf(OfferVideo source) =>
        source switch
        {
            { Range: OfferTarget.Hdr10Range or Hdr10Plus } => OfferTarget.Hdr10Range,
            { Range: DolbyVision, HdrVersion: DolbyVisionOnHdr10 } => OfferTarget.Hdr10Range,
            { Range: OfferTarget.HlgRange } => OfferTarget.HlgRange,
            { Range: DolbyVision, HdrVersion: DolbyVisionOnHlg } => OfferTarget.HlgRange,
            { Range: OfferTarget.StandardRange, BitDepth: >= SpeedIndex.TenBitDepth } =>
                OfferTarget.StandardRange,
            _ => null,
        };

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
                    BitDepth: source.BitDepth ?? SpeedIndex.PlainBitDepth,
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
    private static OfferVideo EncodeVideo(OfferVideo source, PictureKind kind, LiveQuality quality)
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
            BitDepth = kind.BitDepth,
            Range = source.Range is null ? null : kind.Range,
            Unknown = unknown.Count > 0 ? unknown : null,
        };
    }

    private static int ToEven(double pixels) =>
        2 * Convert.ToInt32(Math.Round(pixels / 2, MidpointRounding.AwayFromZero));

    internal static OfferSound EncodeSound(OfferSound source)
    {
        int? channels = source.Channels is { } count
            ? Math.Min(count, OfferTarget.MaxMadeChannels)
            : null;
        return new()
        {
            Codec = SoundCodec,
            Version = "lc",
            Channels = channels,
            BitrateKbps = channels is { } made ? OfferTarget.MadeSoundKbps(made) : null,
            Language = source.Language,
            Unknown = source.Unknown,
        };
    }

    internal static int? LargestKbps(List<OfferSound> sound) =>
        sound.Exists(track => track.BitrateKbps is null)
            ? null
            : sound.Max(track => track.BitrateKbps);
}
