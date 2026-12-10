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

using NoMercy.Database.Queries.Titles;

namespace NoMercy.Database.Queries.Paging;

public static class TitlePaging
{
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
