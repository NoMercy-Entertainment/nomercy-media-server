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
using NoMercy.Encoder.Codecs;
using NoMercy.Encoder.Pipeline;

namespace NoMercy.Encoder.Output;

/// <summary>What a version line says: the picture together with its sound group.</summary>
internal static class HlsVersionLine
{
    // Released players drop a version whose CODECS they cannot play, so a line names no
    // stream that the server never named: a copied picture, or a copied sound on its own.
    public static bool NamesPicture(string encoderName) =>
        CodecFamilyClassifier.ClassifyVideo(encoderName) is not VideoCodecType.Copy;

    public static bool NamesSound(AudioOutputPlan audio, bool hasMoreSoundGroups)
    {
        string token = audio.CodecToken.ToLowerInvariant();
        bool isCopy = audio.Action == StreamAction.Copy;
        // A copied Dolby or DTS rendition is named beside another group, so a player can pass it by.
        if (isCopy && hasMoreSoundGroups)
            return token is "ac3" or "eac3" or "dts";

        return !string.Equals(audio.EncoderName, "copy", StringComparison.OrdinalIgnoreCase)
            && !(isCopy && token == "dts");
    }

    // A player may switch to any track of the group, so the version needs room for the heaviest
    // and names every codec in it. One unknown codec leaves the whole list unknown.
    public static VariantMetrics Of(
        VariantMetrics picture,
        IReadOnlyCollection<VariantMetrics> sound,
        bool namesSound
    )
    {
        List<string?> codecs =
        [
            picture.Codec,
            .. namesSound ? sound.Select(track => track.Codec).Distinct() : [],
        ];

        return new(
            picture.PeakBandwidth
                + sound.Select(track => track.PeakBandwidth).DefaultIfEmpty().Max(),
            picture.AverageBandwidth
                + sound.Select(track => track.AverageBandwidth).DefaultIfEmpty().Max(),
            codecs.Contains(null) ? null : string.Join(',', codecs)
        );
    }
}
