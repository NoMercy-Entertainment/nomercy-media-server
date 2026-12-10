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

using NoMercy.Database.Models.Common;

namespace NoMercy.Data.Queries;

/// <summary>Query bricks over title cards and the titles they come from: which library, which letter, what order, which part.</summary>
public static class TitleCardRowBricks
{
    public static IQueryable<T> InLibrary<T>(this IQueryable<T> titles, Ulid libraryId)
        where T : class, IHasLibrary => titles.Where(title => title.LibraryId == libraryId);

    /// <summary>The titles listed under one letter: A to Z by the first letter, "#" for the rest.</summary>
    public static IQueryable<TitleCardRow> FromLetter(
        this IQueryable<TitleCardRow> rows,
        string letter
    )
    {
        if (letter is "#" or "_")
            return rows.Where(row =>
                string.Compare(row.TitleSort, "a") < 0 || string.Compare(row.TitleSort, "{") >= 0
            );

        string prefix = letter.ToLowerInvariant();
        return rows.Where(row => row.TitleSort.StartsWith(prefix));
    }

    /// <summary>Title order; the kind and id break a tie, so every row has one place and a cursor can resume after it.</summary>
    public static IOrderedQueryable<TitleCardRow> ByTitle(this IQueryable<TitleCardRow> rows) =>
        rows.OrderBy(row => row.TitleSort).ThenBy(row => row.Kind).ThenBy(row => row.Id);

    /// <summary>The <paramref name="count"/> rows in title order after <paramref name="cursor"/>.</summary>
    public static IQueryable<TitleCardRow> After(
        this IQueryable<TitleCardRow> rows,
        TitleCursor cursor,
        int count
    ) =>
        rows.Where(row =>
                string.Compare(row.TitleSort, cursor.TitleSort) > 0
                || (
                    row.TitleSort == cursor.TitleSort
                    && (
                        string.Compare(row.Kind, cursor.Kind) > 0
                        || (row.Kind == cursor.Kind && row.Id > cursor.Id)
                    )
                )
            )
            .ByTitle()
            .Take(count);
}
