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

namespace NoMercy.Database.Queries.Music;

/// <summary>Reads the length of a track as the store keeps it.</summary>
public static class MusicTrackLength
{
    // Hours, minutes and seconds as the store keeps them, or minutes and seconds alone.
    private static readonly string[] LengthFormats =
    [
        @"h\:mm\:ss",
        @"h\:mm\:ss\.FFFFFFF",
        @"m\:ss",
        @"m\:ss\.FFFFFFF",
    ];

    /// <summary>The seconds of "00:03:00" or "04:12"; a track without a readable length has none.</summary>
    public static double? Seconds(string duration) =>
        TimeSpan.TryParseExact(
            duration,
            LengthFormats,
            CultureInfo.InvariantCulture,
            out TimeSpan length
        ) switch
        {
            true => length.TotalSeconds,
            false => null,
        };
}
