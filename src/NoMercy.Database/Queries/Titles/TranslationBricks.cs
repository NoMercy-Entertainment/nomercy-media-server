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

namespace NoMercy.Database.Queries.Titles;

/// <summary>The stored text of one language, loaded with its title.</summary>
internal static class TranslationBricks
{
    public static IQueryable<Movie> WithTranslations(
        this IQueryable<Movie> movies,
        string? language
    ) => movies.Include(movie => movie.Translations.Where(text => text.Iso6391 == language));

    /// <summary>The episode's own text and its show's.</summary>
    public static IQueryable<Episode> WithTranslations(
        this IQueryable<Episode> episodes,
        string? language
    ) =>
        episodes
            .Include(episode => episode.Translations.Where(text => text.Iso6391 == language))
            .Include(episode => episode.Tv)
                .ThenInclude(tv => tv.Translations.Where(text => text.Iso6391 == language));
}
