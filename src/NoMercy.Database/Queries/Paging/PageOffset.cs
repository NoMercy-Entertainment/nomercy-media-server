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

namespace NoMercy.Database.Queries.Paging;

/// <summary>
/// Where a part of an ordered list that has no title key starts: how many rows come before it.
/// It travels as an opaque mark, like <see cref="TitleCursor"/>.
/// </summary>
public static class PageOffset
{
    /// <summary>The rows before the part <paramref name="mark"/> names; no mark, or a bad one, is 0.</summary>
    public static int FromMark(string? mark) =>
        (int.TryParse(PageMark.PlaceOf(mark), out int offset) && offset > 0) switch
        {
            true => offset,
            false => 0,
        };

    /// <summary>The mark of the part after one of <paramref name="count"/> rows; null when it was not full.</summary>
    public static string? MarkAfter(int offset, int count, int partSize) =>
        (count >= partSize) switch
        {
            true => PageMark.Of((offset + count).ToString()),
            false => null,
        };

    /// <summary>The part of an ordered list that starts at <paramref name="offset"/>.</summary>
    public static List<T> Slice<T>(IReadOnlyList<T> all, int offset, int partSize) =>
        [.. all.Skip(offset).Take(partSize)];
}
