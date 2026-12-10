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

namespace NoMercy.Database.Queries.Titles;

public static class TitleOrders
{
    /// <summary>Title order; the kind and id break a tie, so every row has one place and a cursor can resume after it.</summary>
    public static IOrderedQueryable<TitleCardRow> ByTitle(this IQueryable<TitleCardRow> rows) =>
        rows.OrderBy(row => row.TitleSort).ThenBy(row => row.Kind).ThenBy(row => row.Id);
}
