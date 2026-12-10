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

using System.Buffers.Text;
using System.Text;

namespace NoMercy.Data.Queries;

/// <summary>
/// Where a part of a title list ends, in title order: the next part starts after it.
/// It travels as an opaque mark, so a client never reads or builds one.
/// </summary>
public sealed record TitleCursor(string TitleSort, string Kind, int Id)
{
    /// <summary>Before every title: the empty sort key and kind sort first.</summary>
    public static readonly TitleCursor Start = new(string.Empty, string.Empty, 0);

    public static TitleCursor Of(TitleCardRow row) => new(row.TitleSort, row.Kind, row.Id);

    public string ToMark() =>
        Base64Url.EncodeToString(Encoding.UTF8.GetBytes($"{Kind}\n{Id}\n{TitleSort}"));

    /// <summary>The cursor of a mark; no mark, or one this server did not make, is the start.</summary>
    public static TitleCursor FromMark(string? mark)
    {
        if (string.IsNullOrEmpty(mark))
            return Start;

        try
        {
            string[] parts = Encoding
                .UTF8.GetString(Base64Url.DecodeFromChars(mark))
                .Split('\n', 3);

            return parts.Length == 3 && int.TryParse(parts[1], out int id)
                ? new(parts[2], parts[0], id)
                : Start;
        }
        catch (FormatException)
        {
            return Start;
        }
    }
}
