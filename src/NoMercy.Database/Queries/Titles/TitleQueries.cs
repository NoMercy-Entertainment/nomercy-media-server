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
using NoMercy.Database.Viewers;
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
public sealed class TitleQueries(ViewerContexts contexts)
{
    /// <summary>The hero art of one title, its logo and poster in the language of the viewer or English.</summary>
    public async Task<HeroArt> HeroArt(string kind, int id, CancellationToken ct)
    {
        string language = contexts.Viewer.Language ?? string.Empty;
        await using MediaContext context = await contexts.Open(ct);

        IQueryable<Image> images = kind switch
        {
            MediaTypes.TvMediaType => context.Images.Where(image => image.TvId == id),
            _ => context.Images.Where(image => image.MovieId == id),
        };

        return await ArtOf(images, language, ct);
    }

    private static async Task<HeroArt> ArtOf(
        IQueryable<Image> images,
        string language,
        CancellationToken ct
    )
    {
        string? textless = await images
            .WithType(ArtRules.PosterType)
            .WithoutLanguage()
            .BestFilePath()
            .FirstOrDefaultAsync(ct);

        return new()
        {
            Poster = textless
                ?? await images
                    .WithType(ArtRules.PosterType)
                    .InLanguageOrEnglish(language)
                    .FirstOrDefaultAsync(ct),
            PosterIsTextless = textless is not null,
            Logo = await images
                .WithType(ArtRules.LogoType)
                .InLanguageOrEnglish(language)
                .FirstOrDefaultAsync(ct),
        };
    }

    /// <summary>Whether the viewer watched this movie, or every playable episode of this show.</summary>
    public async Task<bool> IsWatched(string kind, int id, CancellationToken ct)
    {
        bool isShow = kind == MediaTypes.TvMediaType;
        await using MediaContext context = await contexts.Open(ct);

        return await WatchedTitles.Of(context, contexts.Viewer.UserId, isShow, id).AnyAsync(ct);
    }

    /// <summary>Whether the viewer likes this movie or show.</summary>
    public async Task<bool> IsLiked(string kind, int id, CancellationToken ct)
    {
        Guid userId = contexts.Viewer.UserId;
        await using MediaContext context = await contexts.Open(ct);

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
}
