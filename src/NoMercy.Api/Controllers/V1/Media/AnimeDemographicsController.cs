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

using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NoMercy.Api.DTOs.Media;
using NoMercy.Api.DTOs.Media.Components;
using NoMercy.Authorization;
using NoMercy.Database.Queries.Anime;
using NoMercy.Database.Queries.Titles;
using NoMercy.NmSystem.Extensions;

namespace NoMercy.Api.Controllers.V1.Media;

[ApiController]
[Tags("Anime Demographics")]
[ApiVersion(1.0)]
[Authorize(Policy = MediaPermissionKeys.MediaRead)]
[Route("api/v{version:apiVersion}/anime/demographics")]
public class AnimeDemographicsController(AnimeDemographicQueries animeDemographicQueries)
    : BaseController
{
    [HttpGet]
    [ResponseCache(NoStore = true)]
    public async Task<IActionResult> Demographics(
        [FromQuery] PageRequestDto request,
        CancellationToken ct = default
    )
    {
        Guid userId = User.UserId();
        string language = Language();

        List<AnimeDemographicWithCountsDto> demographicDtos =
            await animeDemographicQueries.GetDemographicsWithCountsAsync(
                userId,
                language,
                request.Take,
                request.Page,
                ct
            );

        List<GroupCardData> demographicCards =
        [
            .. demographicDtos
                .Where(d => d.TvShowsWithVideo > 0 || d.MoviesWithVideo > 0)
                .Select(dto => new GroupCardData(dto)),
        ];

        if (request.Version != "lolomo")
        {
            ComponentEnvelope response = Component
                .Grid()
                .WithId("anime-demographics")
                .WithItems(demographicCards.Select(card => Component.GroupCard().WithData(card)));

            return Ok(ComponentResponse.From(response));
        }

        List<ComponentEnvelope> components = new();

        foreach (string letter in Letters)
        {
            int index = Array.IndexOf(Letters, letter);

            List<GroupCardData> carouselItems = demographicCards
                .Where(card => AlphaBucket.Matches(card.TitleSort, letter))
                .OrderBy(card => card.TitleSort)
                .ToList();

            if (carouselItems.Count == 0)
                continue;

            components.Add(
                Component
                    .Carousel()
                    .WithId(letter)
                    .WithTitle(letter)
                    .WithNavigation(
                        index switch
                        {
                            0 => null,
                            _ => Letters.ElementAtOrDefault(index - 1) ?? null,
                        },
                        (index == Letters.Length - 1) switch
                        {
                            true => null,
                            false => Letters.ElementAtOrDefault(index + 1) ?? null,
                        }
                    )
                    .WithItems(carouselItems.Select(card => Component.GroupCard().WithData(card)))
            );
        }

        return Ok(ComponentResponse.From(LolomoPage("anime-demographics", components)));
    }

    [HttpGet]
    [Route("{demographicId}")]
    [ResponseCache(NoStore = true)]
    public async Task<IActionResult> Demographic(
        int demographicId,
        [FromQuery] PageRequestDto request,
        CancellationToken ct = default
    )
    {
        Guid userId = User.UserId();

        string language = Language();
        string country = Country();

        (
            AnimeDemographicDetailDto? demographicDetail,
            List<HomeMovieCardDto> movies,
            List<HomeTvCardDto> tvShows
        ) = await animeDemographicQueries.GetDemographicCardsAsync(
            userId,
            demographicId,
            language,
            country,
            request.Take,
            request.Page,
            ct
        );

        if (demographicDetail is null || (movies.Count == 0 && tvShows.Count == 0))
            return NotFoundResponse("Anime demographic not found");

        ComponentEnvelope response = request.Version switch
        {
            "lolomo" => LolomoPage(
                "anime-demographic-carousels",
                [
                    TitleCardCarousel(
                        "anime-demographic-carousels",
                        demographicDetail.TranslatedName ?? demographicDetail.Name,
                        movies,
                        tvShows
                    ),
                ]
            ),
            _ => TitleCardGrid("anime-demographic-items", movies, tvShows),
        };

        return Ok(ComponentResponse.From(response));
    }
}
