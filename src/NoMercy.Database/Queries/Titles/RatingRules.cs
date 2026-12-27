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
using Microsoft.EntityFrameworkCore;
using NoMercy.Database.Models.Common;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;

namespace NoMercy.Database.Queries.Titles;

/// <summary>Which stored rating a viewer sees: one of their country, else one of the fallback country, by the stored order.</summary>
internal sealed class RatingRules(string country)
{
    private const string FallbackCountry = "US";
    private const int StepRank = 1_000_000;

    // Ratings of the country sort first, then the fallback country, then the rest by the stored order.
    public Expression<Func<Certification, int>> Rank { get; } =
        rating =>
            (
                rating.Iso31661 == country ? 0
                : rating.Iso31661 == FallbackCountry ? StepRank
                : 2 * StepRank
            ) + rating.Order;

    // A rating of neither country has no text, so a title that has only those shows none.
    public Expression<Func<Certification, string?>> Text { get; } =
        rating =>
            rating.Iso31661 == country || rating.Iso31661 == FallbackCountry ? rating.Rating : null;

    public Expression<Func<Certification, bool>> Own { get; } =
        rating => rating.Iso31661 == country;

    /// <summary>The movie with its ratings of the country and the fallback country.</summary>
    public IQueryable<Movie> Load(IQueryable<Movie> movies) =>
        movies
            .Include(movie =>
                movie.CertificationMovies.Where(link =>
                    link.Certification.Iso31661 == country
                    || link.Certification.Iso31661 == FallbackCountry
                )
            )
                .ThenInclude(link => link.Certification);

    /// <summary><see cref="Load(IQueryable{Movie})"/> in stored id order, as collections and specials read them.</summary>
    public IQueryable<Movie> LoadById(IQueryable<Movie> movies) =>
        movies
            .Include(movie =>
                movie
                    .CertificationMovies.Where(link =>
                        link.Certification.Iso31661 == country
                        || link.Certification.Iso31661 == FallbackCountry
                    )
                    .OrderBy(link => link.CertificationId)
            )
                .ThenInclude(link => link.Certification);

    /// <summary>The episode with its show's ratings.</summary>
    public IQueryable<Episode> Load(IQueryable<Episode> episodes) =>
        episodes
            .Include(episode => episode.Tv)
                .ThenInclude(tv =>
                    tv.CertificationTvs.Where(link =>
                        link.Certification.Iso31661 == country
                        || link.Certification.Iso31661 == FallbackCountry
                    )
                )
                    .ThenInclude(link => link.Certification);

    /// <summary><see cref="Load(IQueryable{Episode})"/> in stored id order.</summary>
    public IQueryable<Episode> LoadById(IQueryable<Episode> episodes) =>
        episodes
            .Include(episode => episode.Tv)
                .ThenInclude(tv =>
                    tv.CertificationTvs.Where(link =>
                            link.Certification.Iso31661 == country
                            || link.Certification.Iso31661 == FallbackCountry
                        )
                        .OrderBy(link => link.CertificationId)
                )
                    .ThenInclude(link => link.Certification);
}
