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

using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Overview;

namespace NoMercy.Database.Queries.Titles;

/// <summary>One collection or special as the queries that read it; each is empty for a viewer who cannot see it.</summary>
public sealed record TitleSet
{
    public required IQueryable<OverviewCardRow> Card { get; init; }
    public required IQueryable<Movie> Movies { get; init; }
    public required IQueryable<Tv> Shows { get; init; }

    /// <summary>The episodes the set itself holds, not all episodes of its shows.</summary>
    public required IQueryable<Episode> Episodes { get; init; }

    /// <summary>The users who like the set.</summary>
    public required IQueryable<Guid> Likes { get; init; }

    /// <summary>The users who have the set on their watch list.</summary>
    public required IQueryable<Guid> Watchers { get; init; }

    /// <summary>The movies as a credit names them: a credit has a movie or a show.</summary>
    public IQueryable<int?> MovieIds => Movies.Select(movie => (int?)movie.Id);

    /// <summary>The shows as a credit names them.</summary>
    public IQueryable<int?> ShowIds => Shows.Select(show => (int?)show.Id);
}
