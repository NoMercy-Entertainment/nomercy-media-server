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

using Microsoft.EntityFrameworkCore;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Movies;
using NoMercy.Database.Queries.TvShows;

namespace NoMercy.Database.Queries.Titles;

/// <summary>The bricks the title lists of a genre, a group, a collection and a special share.</summary>
internal static class TitleLists
{
    /// <summary>The playable movies and shows as cards, in title order.</summary>
    public static Task<List<TitleCardRow>> PlayableByTitle(
        IQueryable<Movie> movies,
        IQueryable<Tv> shows,
        string? language,
        CancellationToken ct
    ) =>
        movies
            .Playable()
            .AsCardRow(language)
            .Concat(shows.Playable().AsCardRow(language))
            .ByTitle()
            .AsNoTracking()
            .AsSingleQuery()
            .ToListAsync(ct);

    /// <summary>The cards of these movies and shows, in no order.</summary>
    public static Task<List<TitleCardRow>> CardsOf(
        MediaContext context,
        IReadOnlyCollection<int> movieIds,
        IReadOnlyCollection<int> tvIds,
        string? language,
        CancellationToken ct
    ) =>
        context
            .Movies.Among(movieIds)
            .AsCardRow(language)
            .Concat(context.Tvs.Among(tvIds).AsCardRow(language))
            .AsNoTracking()
            .AsSingleQuery()
            .ToListAsync(ct);
}
