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
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Shared;

namespace NoMercy.Database.Queries.Titles;

/// <summary>The image picks a title page makes: a type, a language, the best voted.</summary>
internal static class ImageBricks
{
    public static IQueryable<Image> WithType(this IQueryable<Image> images, string type) =>
        images.Where(art => art.Type == type);

    // The movie and show playlists send an English logo wider than high; the reader picks the best.
    public static IQueryable<Movie> WithEnglishWideLogos(this IQueryable<Movie> movies) =>
        movies.Include(movie =>
            movie.Images.Where(art =>
                art.Type == ArtRules.LogoType
                && art.Iso6391 == ArtRules.FallbackLanguage
                && art.Width > art.Height
            )
        );

    public static IQueryable<Episode> WithEnglishWideShowLogos(this IQueryable<Episode> episodes) =>
        episodes
            .Include(episode => episode.Tv)
                .ThenInclude(tv =>
                    tv.Images.Where(art =>
                        art.Type == ArtRules.LogoType
                        && art.Iso6391 == ArtRules.FallbackLanguage
                        && art.Width > art.Height
                    )
                );

    // The collection and special playlists send the best voted logo of any language or shape.
    public static IQueryable<Movie> WithBestLogo(this IQueryable<Movie> movies) =>
        movies.Include(movie =>
            movie
                .Images.Where(art => art.Type == ArtRules.LogoType)
                .OrderByDescending(art => art.VoteAverage)
                .ThenBy(art => art.Id)
                .Take(1)
        );

    public static IQueryable<Episode> WithBestShowLogo(this IQueryable<Episode> episodes) =>
        episodes
            .Include(episode => episode.Tv)
                .ThenInclude(tv =>
                    tv.Images.Where(art => art.Type == ArtRules.LogoType)
                        .OrderByDescending(art => art.VoteAverage)
                        .ThenBy(art => art.Id)
                        .Take(1)
                );

    public static IQueryable<Image> WithoutLanguage(this IQueryable<Image> images) =>
        images.Where(art => art.Iso6391 == null);

    /// <summary>The file paths, best voted first; an equal vote goes to the lowest id.</summary>
    public static IQueryable<string?> BestFilePath(this IQueryable<Image> images) =>
        images
            .OrderByDescending(art => art.VoteAverage)
            .ThenBy(art => art.Id)
            .Select(art => art.FilePath);

    /// <summary>The file paths in <paramref name="language"/> or English, the language first, then best voted.</summary>
    public static IQueryable<string?> InLanguageOrEnglish(
        this IQueryable<Image> images,
        string language
    ) =>
        images
            .Where(art => art.Iso6391 == language || art.Iso6391 == ArtRules.FallbackLanguage)
            .OrderByDescending(art => art.Iso6391 == language)
            .ThenByDescending(art => art.VoteAverage)
            .ThenBy(art => art.Id)
            .Select(art => art.FilePath);
}
