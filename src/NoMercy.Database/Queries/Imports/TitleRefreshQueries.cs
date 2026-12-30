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

namespace NoMercy.Database.Queries.Imports;

public static class TitleRefreshQueries
{
    public static async Task<List<LibraryMovie>> ChangedMovieLinksAsync(
        MediaContext context,
        HashSet<int> changedIds,
        CancellationToken ct
    )
    {
        List<LibraryMovie> links = await context.LibraryMovie.ToListAsync(ct);
        return links.Where(link => changedIds.Contains(link.MovieId)).ToList();
    }

    public static async Task<List<(int Id, Ulid LibraryId)>> ChangedShowsAsync(
        MediaContext context,
        HashSet<int> changedIds,
        CancellationToken ct
    )
    {
        var shows = await context
            .Tvs.Where(show => changedIds.Contains(show.Id))
            .Select(show => new { show.Id, show.LibraryId })
            .ToListAsync(ct);
        return
        [
            .. shows
                .Where(show => show.LibraryId != Ulid.Empty)
                .Select(show => (show.Id, show.LibraryId)),
        ];
    }

    public static async Task<List<int>> ChangedPeopleAsync(
        MediaContext context,
        HashSet<int> changedIds,
        CancellationToken ct
    )
    {
        List<int> ids = await context.People.Select(person => person.Id).ToListAsync(ct);
        return ids.Where(changedIds.Contains).ToList();
    }

    public static async Task<List<(int Id, Ulid LibraryId)>> RescanTitlesAsync(
        MediaContext context,
        IReadOnlyCollection<int> episodeIds,
        IReadOnlyCollection<int> movieIds,
        CancellationToken ct
    )
    {
        var shows = await context
            .Episodes.AsNoTracking()
            .IgnoreQueryFilters()
            .Where(episode => episodeIds.Contains(episode.Id))
            .Select(episode => new { episode.TvId, episode.Tv.LibraryId })
            .Distinct()
            .ToListAsync(ct);
        var movies = await context
            .Movies.AsNoTracking()
            .IgnoreQueryFilters()
            .Where(movie => movieIds.Contains(movie.Id))
            .Select(movie => new { movie.Id, movie.LibraryId })
            .ToListAsync(ct);
        return
        [
            .. shows.Select(show => (show.TvId, show.LibraryId)),
            .. movies.Select(movie => (movie.Id, movie.LibraryId)),
        ];
    }
}
