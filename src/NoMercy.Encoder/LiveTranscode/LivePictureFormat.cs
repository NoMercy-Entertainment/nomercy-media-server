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
using NoMercy.Encoder.LiveTranscode.Offers;

namespace NoMercy.Encoder.LiveTranscode;

/// <summary>Bit depth and range of the picture that a live run writes, for ffmpeg and for the playlist.</summary>
/// <param name="Transfer">The transfer ffmpeg writes in the picture; null = SDR.</param>
/// <param name="PlaylistRange">The word of VIDEO-RANGE in an HLS playlist.</param>
public sealed record LivePictureFormat(int BitDepth, string? Transfer, string PlaylistRange)
{
    private const int TenBits = 10;
    private const string PlainPixels = "yuv420p";

    // The lowest level: the text builder raises it to what the size and frame rate need.
    private const string LowestLevel = "3.0";

    private static readonly CodecRegistry Registry = new();

    public bool KeepsHdr => Transfer is not null;

    private bool IsTenBit => BitDepth == TenBits;

    /// <param name="target">The target the player chose; null = 8-bit SDR.</param>
    public static LivePictureFormat Of(OfferTarget? target)
    {
        int bitDepth = target?.Video?.BitDepth ?? 8;
        return target?.Video?.Range switch
        {
            OfferTarget.Hdr10Range => new(bitDepth, "smpte2084", "PQ"),
            OfferTarget.HlgRange => new(bitDepth, "arib-std-b67", "HLG"),
            _ => new(bitDepth, Transfer: null, "SDR"),
        };
    }

    private string PixelsOf(string encoder)
    {
        if (!IsTenBit)
            return PlainPixels;

        return
            Registry.GetVideoEncoderByName(encoder) is { PixelFormat10Bit: { Length: > 0 } pixels }
            ? pixels
            : throw new NotSupportedException($"{encoder} writes no {BitDepth}-bit picture");
    }

    /// <returns>The last filters: the pixel format, and for HDR the tags that tell a player so.</returns>
    /// <exception cref="NotSupportedException">The encoder writes no 10-bit picture.</exception>
    public string FiltersFor(string encoder)
    {
        string format = $"format={PixelsOf(encoder)}";
        // As a filter: ffmpeg ignores -color_primaries and -color_trc for a filtered picture.
        return Transfer is null
            ? format
            : $"{format},setparams=color_primaries=bt2020:color_trc={Transfer}:colorspace=bt2020nc";
    }

    /// <returns>The profile argument of a 10-bit picture that is made again; none for 8-bit.</returns>
    public string[] ProfileFor(LiveQuality quality)
    {
        if (
            !IsTenBit
            || quality.Codec == VideoCodecType.Av1
            || Registry.GetVideoEncoderByName(quality.Encoder) is not { } encoder
        )
            return [];

        string? profile = EncoderArgumentResolver.ResolveProfile(
            profileValue: null,
            encoder,
            BitDepth
        );
        return profile is null ? [] : ["-profile:v", profile];
    }

    /// <returns>The CODECS text of the picture and its sound, or null when one of them is copied: then nobody read it.</returns>
    public string? CodecsOf(OfferTarget target, LiveQuality quality)
    {
        if (target.VideoAction == OfferTarget.Copy || target.SoundAction == OfferTarget.Copy)
            return null;

        string? picture = HlsCodecsStringBuilder.VideoCodecString(
            quality.Encoder,
            profile: null,
            LowestLevel,
            IsTenBit,
            quality.Width,
            quality.Height,
            target.Video?.FrameRate ?? 0
        );
        return $"{picture},{HlsCodecsStringBuilder.ForAacLc()}";
    }
}
