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
using NoMercy.Database.Models.Movies;
using NoMercy.NmSystem.Domain;
using NoMercy.Database.Queries.Titles;

namespace NoMercy.Database.Queries.Movies;

public static class MovieShapes
{
    /// <summary>The movies as cards, as the last brick of a chain.</summary>
    public static IQueryable<TitleCardRow> AsCardRow(
        this IQueryable<Movie> movies,
        string? language
    ) => movies.Select(AsCardRow(language));

    /// <summary>The movies as cards with their library and added time, as the last brick of a chain.</summary>
    public static IQueryable<TitleCardRow> AsPlacedCardRow(
        this IQueryable<Movie> movies,
        string? language
    ) => movies.Select(AsCardRow(language).Placed());

    /// <summary>
    /// The card of a movie. With a <paramref name="language"/>, its translated title and
    /// overview when it has them; without one, the original.
    /// </summary>
    public static Expression<Func<Movie, TitleCardRow>> AsCardRow(string? language) =>
        movie => new TitleCardRow
        {
            Kind = MediaTypes.MovieMediaType,
            Id = movie.Id,
            Title =
                movie
                    .Translations.Where(t =>
                        t.Iso6391 == language && t.Title != null && t.Title != ""
                    )
                    .Select(t => t.Title)
                    .FirstOrDefault() ?? movie.Title,
            TitleSort = movie.TitleSort,
            Overview =
                movie
                    .Translations.Where(t =>
                        t.Iso6391 == language && t.Overview != null && t.Overview != ""
                    )
                    .Select(t => t.Overview)
                    .FirstOrDefault() ?? movie.Overview,
            Poster = movie.Poster,
            Backdrop = movie.Backdrop,
            Logo = movie
                .Images.Where(i => i.Type == "logo" && i.Iso6391 == "en")
                .Select(i => i.FilePath)
                .FirstOrDefault(),
            ColorPalette = movie._colorPalette,
            HaveItems = movie.VideoFiles.Count(v => v.Folder != null),
            NumberOfItems = 1,
        };
}
