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

using System.Linq.Expressions;

namespace NoMercy.Database.Models.TvShows;

/// <summary>
/// The one rule for which shows a library lists: a show with a season 1+ episode
/// that can play. How the show came in (by hand or by a scan) does not matter;
/// a show with 0 playable episodes stays out of every library surface.
/// </summary>
public static class TvLibraryVisibility
{
    public static readonly Expression<Func<Tv, bool>> IsListed = MediaAvailability.TvIsAvailable;

    public static IQueryable<Tv> ListedInLibrary(this IQueryable<Tv> shows) =>
        shows.Where(IsListed);
}
