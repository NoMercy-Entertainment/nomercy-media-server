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
using NoMercy.Database.Queries.Titles;

namespace NoMercy.Database.Queries.Movies;

public static class MovieShapes
{
    /// <summary>The movies as cards, as the last brick of a chain.</summary>
    public static IQueryable<TitleCardRow> AsCardRow(
        this IQueryable<Movie> movies,
        string? language
    ) => movies.AsSource().AsCardRow(language);

    /// <summary>The collections as cards, as the last brick of a chain.</summary>
    public static IQueryable<TitleCardRow> AsCardRow(
        this IQueryable<Collection> collections,
        string? language
    ) => collections.Select(CardSources.Collection).AsCardRow(language);

    /// <summary>The movies as cards with their library and added time, as the last brick of a chain.</summary>
    public static IQueryable<TitleCardRow> AsPlacedCardRow(
        this IQueryable<Movie> movies,
        string? language
    ) => movies.AsSource().AsPlacedCardRow(language);

    internal static IQueryable<TitleSource> AsSource(this IQueryable<Movie> movies) =>
        movies.Select(CardSources.Movie);
}
