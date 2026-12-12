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

namespace NoMercy.MediaProcessing.Segments;

/// <summary>
/// Reads VideoFile.Duration as the scan stores it: the length without its
/// fraction and without a leading "00:", so "23:45" is 23 minutes 45 seconds
/// and "01:30:12" is 1 hour 30 minutes 12 seconds.
/// </summary>
public static class StoredDuration
{
    public static double? Seconds(string? stored)
    {
        if (string.IsNullOrWhiteSpace(stored))
            return null;

        string[] parts = stored.Trim().Split(':');
        double total = 0;
        foreach (string part in parts)
        {
            if (
                !double.TryParse(
                    part,
                    NumberStyles.Float,
                    CultureInfo.InvariantCulture,
                    out double value
                )
            )
                return null;
            total = total * 60 + value;
        }

        return (parts.Length is 2 or 3 && total > 0) switch
        {
            true => total,
            false => null,
        };
    }
}
