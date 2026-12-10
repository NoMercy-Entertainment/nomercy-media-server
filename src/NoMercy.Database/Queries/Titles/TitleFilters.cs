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

namespace NoMercy.Database.Queries.Titles;

/// <summary>Query bricks that pick titles: which library, which user, which letter.</summary>
public static class TitleFilters
{
    public static IQueryable<T> InLibrary<T>(this IQueryable<T> titles, Ulid libraryId)
        where T : class, IHasLibrary => titles.Where(title => title.LibraryId == libraryId);

    /// <summary>The titles in a library <paramref name="userId"/> may see.</summary>
    public static IQueryable<T> VisibleTo<T>(this IQueryable<T> titles, Guid userId)
        where T : class, IHasLibrary =>
        titles.Where(title => title.Library.LibraryUsers.Any(user => user.UserId == userId));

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
}
