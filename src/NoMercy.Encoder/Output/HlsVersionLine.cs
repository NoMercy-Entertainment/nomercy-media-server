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

using NoMercy.Encoder.BuildingBlocks;

namespace NoMercy.Encoder.Output;

/// <summary>What a version line says: the picture together with its sound group.</summary>
internal static class HlsVersionLine
{
    // A player may switch to any track of the group, so the version needs room for the heaviest
    // and names every codec in it. One unknown codec leaves the whole list unknown.
    public static VariantMetrics Of(
        VariantMetrics picture,
        IReadOnlyCollection<VariantMetrics> sound
    )
    {
        List<string?> codecs = [picture.Codec, .. sound.Select(track => track.Codec).Distinct()];

        return new(
            picture.PeakBandwidth
                + sound.Select(track => track.PeakBandwidth).DefaultIfEmpty().Max(),
            picture.AverageBandwidth
                + sound.Select(track => track.AverageBandwidth).DefaultIfEmpty().Max(),
            codecs.Contains(null) ? null : string.Join(',', codecs)
        );
    }
}
