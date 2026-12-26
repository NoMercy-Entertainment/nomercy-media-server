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

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NoMercy.Authorization;
using NoMercy.NmSystem.Domain;
using NoMercy.Pages.Media.Grids;
using NoMercy.Problems;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Admin;

/// <summary>The recommended titles of one kind, the cards the old movies, tv and anime routes list.</summary>
[Authorize(Policy = MediaPermissionKeys.LibraryManage)]
[Tags("Dashboard Recommendations")]
[Page("pages/dashboard/recommendations/{type}", Title = "nav.recommendations")]
public class RecommendationListPageController(
    IRecommendationSource source,
    RecommendationsPageSettings settings
) : RecommendationsGridPage(source, settings)
{
    public const string BadType = "Type must be 'movies', 'tv', or 'anime'";

    protected override string Kind =>
        Type switch
        {
            "movies" => MediaTypes.MovieMediaType,
            "tv" => MediaTypes.TvMediaType,
            "anime" => MediaTypes.AnimeMediaType,
            _ => throw new ServerError(ProblemCatalogue.Request.Malformed, BadType),
        };

    protected override string GridId => $"recommendations-{Type}";

    protected override Text GridTitle =>
        Type switch
        {
            "movies" => "library.recommended.movies",
            "tv" => "library.recommended.tv_shows",
            _ => "library.recommended.anime",
        };

    private string? Type => RouteData.Values["type"]?.ToString();
}
