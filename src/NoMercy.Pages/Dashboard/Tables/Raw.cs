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

namespace NoMercy.Pages.Dashboard.Tables;

/// <summary>The raw text of a cell: bytes, seconds and counts as invariant numbers, times as UTC ISO 8601.</summary>
public static class Raw
{
    public static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    public static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>An unknown number stays an empty cell.</summary>
    public static string? Number(long? value) =>
        value switch
        {
            { } number => Number(number),
            null => null,
        };

    public static string Time(DateTime value) =>
        DateTime.SpecifyKind(value, DateTimeKind.Utc).ToString("O", CultureInfo.InvariantCulture);

    public static string Time(DateTime? value) =>
        value switch
        {
            { } time => Time(time),
            null => string.Empty,
        };

    public static string Flag(bool value) =>
        value switch
        {
            true => "true",
            false => "false",
        };
}
