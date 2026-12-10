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
using NoMercy.Database.Models.Movies;

namespace NoMercy.Database.Queries.Movies;

/// <summary>Query bricks that pick movies. A brick never loads a related list.</summary>
public static class MovieFilters
{
    /// <summary>Movies with a file that can play.</summary>
    public static IQueryable<Movie> Playable(this IQueryable<Movie> movies) =>
        movies.Where(MediaAvailability.MovieIsAvailable);

    /// <summary>The <paramref name="count"/> newest movies of each library; the id breaks a tie.</summary>
    public static IQueryable<Movie> NewestPerLibrary(this IQueryable<Movie> movies, int count) =>
        movies.Where(movie =>
            movies.Count(newer =>
                newer.LibraryId == movie.LibraryId
                && (
                    newer.CreatedAt > movie.CreatedAt
                    || (newer.CreatedAt == movie.CreatedAt && newer.Id < movie.Id)
                )
            ) < count
        );
}
