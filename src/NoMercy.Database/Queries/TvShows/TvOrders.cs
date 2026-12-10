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

using NoMercy.Database.Models.TvShows;

namespace NoMercy.Database.Queries.TvShows;

/// <summary>Query bricks that order shows.</summary>
public static class TvOrders
{
    /// <summary>Newest first; the id breaks a tie.</summary>
    public static IOrderedQueryable<Tv> Newest(this IQueryable<Tv> shows) =>
        shows.OrderByDescending(tv => tv.CreatedAt).ThenBy(tv => tv.Id);
}
