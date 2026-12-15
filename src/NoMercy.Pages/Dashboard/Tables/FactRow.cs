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

namespace NoMercy.Pages.Dashboard.Tables;

/// <summary>One named value of a settings or status page: the key, the label and the value as text.</summary>
public sealed record FactRow(string Key, string Label, string? Value)
{
    public static readonly IReadOnlyList<Column<FactRow>> Columns =
    [
        new("label", "Setting", ColumnKind.Text, row => row.Label),
        new("value", "Value", ColumnKind.Text, row => row.Value),
    ];

    public static readonly TableSort ByLabel = new() { Key = "label" };

    public static string IdOf(FactRow row) => $"fact_{row.Key}";
}
