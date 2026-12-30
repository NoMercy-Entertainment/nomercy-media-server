// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;

namespace NoMercy.Database.Queries.Libraries;

public static class LibraryMembershipQueries
{
    // Older titles can have a primary library but no join row.
    public static async Task<bool> MovieHasLibraryAsync(
        MediaContext context,
        int movieId,
        CancellationToken ct = default
    ) =>
        await context
            .Movies.IgnoreQueryFilters()
            .AsNoTracking()
            .AnyAsync(movie => movie.Id == movieId && movie.LibraryId != default, ct)
        || await context
            .LibraryMovie.IgnoreQueryFilters()
            .AsNoTracking()
            .AnyAsync(link => link.MovieId == movieId, ct);

    public static async Task<bool> ShowHasLibraryAsync(
        MediaContext context,
        int showId,
        CancellationToken ct = default
    ) =>
        await context
            .Tvs.AsNoTracking()
            .AnyAsync(show => show.Id == showId && show.LibraryId != default, ct)
        || await context.LibraryTv.AsNoTracking().AnyAsync(link => link.TvId == showId, ct);
}
