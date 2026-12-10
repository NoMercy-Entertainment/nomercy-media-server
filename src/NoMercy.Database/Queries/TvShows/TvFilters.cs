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

using NoMercy.Database.Models;
using NoMercy.Database.Models.TvShows;

namespace NoMercy.Database.Queries.TvShows;

/// <summary>Query bricks that pick shows. A brick never loads a related list.</summary>
public static class TvFilters
{
    /// <summary>Shows with an episode that can play.</summary>
    public static IQueryable<Tv> Playable(this IQueryable<Tv> shows) =>
        shows.Where(MediaAvailability.TvIsAvailable);

    /// <summary>The shows with one of these ids.</summary>
    public static IQueryable<Tv> Among(this IQueryable<Tv> shows, IReadOnlyCollection<int> ids) =>
        shows.Where(tv => ids.Contains(tv.Id));
}
