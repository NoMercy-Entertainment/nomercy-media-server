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

namespace NoMercy.Encoder.LiveTranscode.Offers;

/// <summary>The targets for sound that some devices refuse: AAC is made, and a picture can stay as it is.</summary>
internal static class OfferSoundTargets
{
    private const string PlayedEverywhere = "Aac";
    private const string CopyEncoder = "copy";

    public static bool IsRefusable(List<OfferSound> sound) =>
        sound.Exists(track =>
            !track.Codec.Equals(PlayedEverywhere, StringComparison.OrdinalIgnoreCase)
        );

    /// <returns>One target for each picture of the file that the server can send on as it is.</returns>
    public static List<OfferTarget> CopyPictures(IReadOnlyList<OfferVersion> versions) =>
        [
            .. versions
                .Where(version => IsRefusable(version.Sound))
                .Select(CopyPicture)
                .OfType<OfferTarget>()
                .DistinctBy(target => target.Id),
        ];

    private static OfferTarget? CopyPicture(OfferVersion version)
    {
        // Without a base picture a player that knows no Dolby Vision shows wrong colors.
        if (
            version.Video is not { } video
            || video is { Range: "dolbyvision", HdrVersion: "5" }
            || !Enum.TryParse(video.Codec, ignoreCase: true, out VideoCodecType codec)
            || codec is not (VideoCodecType.H264 or VideoCodecType.H265 or VideoCodecType.Av1)
        )
            return null;

        List<OfferSound> sound = [.. version.Sound.Select(OfferTargetBuilder.EncodeSound)];
        return new()
        {
            Id = $"t:copy:{codec}:{video.Width}x{video.Height}:{video.Range ?? "unknown"}",
            Container =
                codec == VideoCodecType.H264
                    ? OfferTarget.TransportStream
                    : OfferTarget.FragmentedMp4,
            BitrateKbps = video.BitrateKbps + OfferTargetBuilder.LargestKbps(sound),
            VideoAction = OfferTarget.Copy,
            SoundAction = OfferTarget.Encode,
            Video = video,
            Sound = sound,
            Quality = DescribeAsIs(video, codec),
        };
    }

    private static LiveQuality DescribeAsIs(OfferVideo video, VideoCodecType codec) =>
        new(
            Id: $"{video.Height}p",
            Label: $"{video.Height}p",
            Width: video.Width,
            Height: video.Height,
            Codec: codec,
            BitrateKbps: video.BitrateKbps ?? 0,
            Encoder: CopyEncoder,
            IsHardwareAccelerated: false,
            ExpectedSpeed: 1,
            CanRealtime: true
        );
}
