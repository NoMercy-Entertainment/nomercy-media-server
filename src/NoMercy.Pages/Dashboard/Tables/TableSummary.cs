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

using NoMercy.Kit.Own;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Tables;

/// <summary>One total above a table, raw: the kit kind says which display helper shows it. A date that is not there gives no entry.</summary>
public static class TableSummary
{
    public static DataTableSummary Count(string key, Text label, long value) =>
        new(key, label.Key, Raw.Number(value), "count");

    public static DataTableSummary Bytes(string key, Text label, long value) =>
        new(key, label.Key, Raw.Number(value), "bytes");

    public static DataTableSummary Text(string key, Text label, string value) =>
        new(key, label.Key, value, "text");

    public static DataTableSummary? Date(string key, Text label, DateTime? value) =>
        value switch
        {
            { } time => new(key, label.Key, Raw.Time(time), "date"),
            null => null,
        };

    public static IReadOnlyList<DataTableSummary> From(params DataTableSummary?[] entries) =>
        [.. entries.OfType<DataTableSummary>()];
}
