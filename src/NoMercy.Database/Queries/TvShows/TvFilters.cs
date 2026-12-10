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

/// <summary>Query bricks that pick shows. Which shows a library lists is <see cref="TvLibraryVisibility.ListedInLibrary"/>.</summary>
public static class TvFilters
{
    /// <summary>The <paramref name="count"/> newest shows of each library; the id breaks a tie.</summary>
    public static IQueryable<Tv> NewestPerLibrary(this IQueryable<Tv> shows, int count) =>
        shows.Where(tv =>
            shows.Count(newer =>
                newer.LibraryId == tv.LibraryId
                && (
                    newer.CreatedAt > tv.CreatedAt
                    || (newer.CreatedAt == tv.CreatedAt && newer.Id < tv.Id)
                )
            ) < count
        );
}
