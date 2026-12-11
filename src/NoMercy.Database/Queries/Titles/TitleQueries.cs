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
using NoMercy.Database.Models;
using NoMercy.Database.Models.Common;
using NoMercy.Database.Queries.Shared;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Database.Queries.Titles;

/// <summary>The art a hero leads with: a poster without lettering when there is one, and the logo.</summary>
public sealed record HeroArt
{
    public string? Poster { get; init; }
    public bool PosterIsTextless { get; init; }
    public string? Logo { get; init; }
}

/// <summary>Reads about one movie or show, each one small query.</summary>
public sealed class TitleQueries(IDbContextFactory<MediaContext> contextFactory)
{
    /// <summary>The hero art of one title, its logo and poster in <paramref name="language"/> or English.</summary>
    public async Task<HeroArt> HeroArt(string kind, int id, string language, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        IQueryable<Image> images = kind switch
        {
            MediaTypes.TvMediaType => context.Images.Where(image => image.TvId == id),
            _ => context.Images.Where(image => image.MovieId == id),
        };

        string? logo = await InLanguage(images, ArtRules.LogoType, language)
            .FirstOrDefaultAsync(ct);
        string? textless = await images
            .Where(image => image.Type == "poster" && image.Iso6391 == null)
            .OrderByDescending(image => image.VoteAverage)
            .ThenBy(image => image.Id)
            .Select(image => image.FilePath)
            .FirstOrDefaultAsync(ct);

        if (textless is not null)
            return new()
            {
                Poster = textless,
                PosterIsTextless = true,
                Logo = logo,
            };

        return new()
        {
            Poster = await InLanguage(images, "poster", language).FirstOrDefaultAsync(ct),
            Logo = logo,
        };
    }

    /// <summary>Whether <paramref name="userId"/> likes this movie or show.</summary>
    public async Task<bool> IsLiked(Guid userId, string kind, int id, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return kind switch
        {
            MediaTypes.TvMediaType => await context.TvUser.AnyAsync(
                row => row.TvId == id && row.UserId == userId,
                ct
            ),
            _ => await context.MovieUser.AnyAsync(
                row => row.MovieId == id && row.UserId == userId,
                ct
            ),
        };
    }

    // The best voted image of a type in the language, falling back to English.
    private static IQueryable<string?> InLanguage(
        IQueryable<Image> images,
        string type,
        string language
    ) =>
        images
            .AsNoTracking()
            .Where(image => image.Type == type)
            .Where(image => image.Iso6391 == language || image.Iso6391 == ArtRules.FallbackLanguage)
            .OrderByDescending(image => image.Iso6391 == language)
            .ThenByDescending(image => image.VoteAverage)
            .ThenBy(image => image.Id)
            .Select(image => image.FilePath);
}
