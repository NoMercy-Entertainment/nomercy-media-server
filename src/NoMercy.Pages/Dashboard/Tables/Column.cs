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

using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Tables;

/// <summary>How the app shows a raw cell value; the words are the kit's.</summary>
public static class ColumnKind
{
    public const string Text = "text";
    public const string Number = "number";
    public const string Size = "size";
    public const string Duration = "duration";
    public const string Time = "time";
    public const string State = "state";
    public const string Link = "link";
}

/// <summary>One column of a table: its key, head words, kind and how a row of <typeparamref name="T"/> fills it.</summary>
public sealed record Column<T>(string Key, Text Label, string Kind, Func<T, string?> Cell)
{
    /// <summary>The cell text; a cell with no value is empty text.</summary>
    public string Text(T item) => Cell(item) ?? string.Empty;
}
