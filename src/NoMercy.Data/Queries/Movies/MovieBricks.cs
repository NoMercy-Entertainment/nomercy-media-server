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
using NoMercy.Database.Models;
using NoMercy.Database.Models.Movies;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Data.Queries.Movies;

/// <summary>Query bricks for movies: filters and the card shape. A brick never loads a related list.</summary>
public static class MovieBricks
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
