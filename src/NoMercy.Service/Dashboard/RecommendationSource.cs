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

using NoMercy.Api.DTOs.Media;
using NoMercy.Api.Services;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Grids;

namespace NoMercy.Service.Dashboard;

/// <summary>The same titles in the same order as the old recommendations endpoint: it reads the same service.</summary>
public sealed class RecommendationSource(RecommendationService recommendations)
    : IRecommendationSource
{
    public async Task<List<PageCard>> For(
        Guid userId,
        string kind,
        int take,
        CancellationToken cancellationToken
    ) =>
        [
            .. (
                await recommendations.GetPersonalizedRecommendationsAsync(
                    userId,
                    kind,
                    take,
                    cancellationToken
                )
            ).Select(CardOf),
        ];

    public static PageCard CardOf(RecommendationDto recommendation) =>
        new()
        {
            Kind = recommendation.Type,
            Id = recommendation.Id.ToString(),
            Title = recommendation.Title ?? string.Empty,
            TitleSort = recommendation.TitleSort ?? string.Empty,
            Link = recommendation.Link.ToString(),
            Overview = recommendation.Overview,
            Poster = recommendation.Poster,
            Backdrop = recommendation.Backdrop,
            ColorPalette = recommendation.ColorPalette,
            HaveItems = 0,
            NumberOfItems = 0,
        };
}
