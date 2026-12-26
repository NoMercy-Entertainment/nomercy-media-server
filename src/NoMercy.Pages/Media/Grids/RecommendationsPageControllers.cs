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

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NoMercy.Authorization;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Domain;
using NoMercy.Pages.Media.Cards;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;

namespace NoMercy.Pages.Media.Grids;

/// <summary>The recommended titles of one kind, in the order of GET /dashboard/recommendations/{kind}.</summary>
public abstract class RecommendationsGridPage(
    IRecommendationSource source,
    RecommendationsPageSettings settings
) : OffsetGridPage
{
    protected abstract string Kind { get; }
    protected abstract string GridId { get; }
    protected abstract Text GridTitle { get; }

    [Slot]
    [UpdateOn<Library>]
    public Task<NMGrid?> Grid(string? after = null) =>
        GridOf(GridId, after, InMemory(All), card => KitCards.Card(card), GridTitle);

    [Slot]
    [UpdateOn<Library>]
    [Words(NothingTitle, NothingMessage)]
    public Task<NMEmptyState?> NothingToShow() => NothingOf(InMemory(All));

    private Task<List<PageCard>> All() =>
        source.For(ClientInfo.Account.UserId(), Kind, settings.Take, Aborted);
}

/// <summary>The recommended movies as a Rune page, beside today's GET /dashboard/recommendations/movies.</summary>
[Tags("Media")]
[Page("pages/recommendations/movies")]
public class RecommendedMoviesPageController(
    IRecommendationSource source,
    RecommendationsPageSettings settings
) : RecommendationsGridPage(source, settings)
{
    protected override string Kind => MediaTypes.MovieMediaType;
    protected override string GridId => "recommendations-movies";
    protected override Text GridTitle => "library.recommended.movies";
}

/// <summary>The recommended shows as a Rune page, beside today's GET /dashboard/recommendations/tv.</summary>
[Tags("Media")]
[Page("pages/recommendations/tv")]
public class RecommendedTvPageController(
    IRecommendationSource source,
    RecommendationsPageSettings settings
) : RecommendationsGridPage(source, settings)
{
    protected override string Kind => MediaTypes.TvMediaType;
    protected override string GridId => "recommendations-tv";
    protected override Text GridTitle => "library.recommended.tv_shows";
}

/// <summary>The recommended anime as a Rune page, beside today's GET /dashboard/recommendations/anime.</summary>
[Tags("Media")]
[Page("pages/recommendations/anime")]
public class RecommendedAnimePageController(
    IRecommendationSource source,
    RecommendationsPageSettings settings
) : RecommendationsGridPage(source, settings)
{
    protected override string Kind => MediaTypes.AnimeMediaType;
    protected override string GridId => "recommendations-anime";
    protected override Text GridTitle => "library.recommended.anime";
}
