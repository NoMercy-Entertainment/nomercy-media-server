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

using NoMercy.Pages.Texts;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Tables;

/// <summary>One named value of a settings or status page: the key, the label and the value as text.</summary>
public sealed record FactRow(string Key, Text Label, string? Value)
{
    public static IReadOnlyList<Column<FactRow>> Columns(ViewerTexts texts) =>
        [
            new("label", "common.setting", ColumnKind.Text, row => texts.Of(row.Label.Key)),
            new("value", "common.value", ColumnKind.Text, row => row.Value),
        ];

    public static readonly TableSort ByLabel = new() { Key = "label" };

    public static string IdOf(FactRow row) => $"fact_{row.Key}";
}
