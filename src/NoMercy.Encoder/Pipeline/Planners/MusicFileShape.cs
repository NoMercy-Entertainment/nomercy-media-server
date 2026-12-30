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
using NoMercy.Encoder.Profiles;

namespace NoMercy.Encoder.Pipeline.Stages;

/// <summary>
/// What a transcoded music file (.flac, .mp3, .m4a) changes when its output
/// declares sample rate 0, "as the source". A null value changes nothing.
/// </summary>
internal sealed record MusicFileShape(int? SampleRate, int? Channels)
{
    private const int HighestLossyRate = 48000;
    private const int CompactDiscRate = 44100;

    private static readonly MusicFileShape AsSource = new(SampleRate: null, Channels: null);

    public static MusicFileShape For(
        AudioOutput output,
        AudioStreamInfo source,
        Container container
    )
    {
        bool isMusicFile = container is Container.Flac or Container.Mp3 or Container.Aac;
        if (!isMusicFile || output.SampleRateHz != 0 || output.Policy == StreamPolicy.Copy)
            return AsSource;

        return new(
            SampleRate: container == Container.Flac ? null : LossyRate(source.SampleRate),
            Channels: output.Channels > 0 && source.Channels > output.Channels
                ? output.Channels
                : null
        );
    }

    // Above 48 kHz a lossy file takes the rate of the source's own family.
    private static int? LossyRate(int sourceRate)
    {
        if (sourceRate <= HighestLossyRate)
            return null;
        return sourceRate % CompactDiscRate == 0 ? CompactDiscRate : HighestLossyRate;
    }
}
