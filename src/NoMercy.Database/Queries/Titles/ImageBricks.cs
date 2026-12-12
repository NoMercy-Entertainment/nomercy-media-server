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

using NoMercy.Database.Models.Media;
using NoMercy.Database.Queries.Shared;

namespace NoMercy.Database.Queries.Titles;

/// <summary>The image picks a title page makes: a type, a language, the best voted.</summary>
internal static class ImageBricks
{
    public static IQueryable<Image> WithType(this IQueryable<Image> images, string type) =>
        images.Where(art => art.Type == type);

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
