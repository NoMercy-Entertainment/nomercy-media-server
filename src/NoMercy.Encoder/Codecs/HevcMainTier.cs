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

namespace NoMercy.Encoder.Codecs;

/// <summary>Keeps a capped 4K HEVC encode in the Main tier: many devices claim no more.</summary>
internal static class HevcMainTier
{
    public static void Apply(
        Dictionary<string, string> flags,
        string encoderName,
        (int Width, int Height, double FrameRate) picture,
        (int PeakKbps, string? Level) asked
    )
    {
        if (CodecFamilyClassifier.ClassifyVideo(encoderName) is not VideoCodecType.H265)
            return;

        int? limit = HlsCodecsStringBuilder.MaxHevc4KMainTierKbps(
            picture.Width,
            picture.Height,
            picture.FrameRate,
            asked.Level
        );

        // A peak above the limit stays in High tier: lowering it would change the picture.
        if (limit is null || asked.PeakKbps > limit)
            return;

        (string Flag, string Value)? tier = TierFlag(encoderName);
        if (tier is null)
            return;

        flags[tier.Value.Flag] = tier.Value.Value;
        // With a larger buffer the encoder raises the level past 5.1 to stay in Main tier.
        if (flags.TryGetValue("-bufsize", out string? buffer))
            flags["-bufsize"] = $"{Math.Min(int.Parse(buffer.TrimEnd('k')), limit.Value)}k";
    }

    // VideoToolbox has no tier setting.
    private static (string, string)? TierFlag(string encoderName) =>
        encoderName switch
        {
            "libx265" => ("-x265-params", "high-tier=0"),
            "hevc_nvenc" or "hevc_qsv" or "hevc_vaapi" => ("-tier", "main"),
            "hevc_amf" => ("-profile_tier", "main"),
            _ => null,
        };
}
