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

using Microsoft.AspNetCore.Mvc;
using Moq;
using NoMercy.Api.DTOs.Media;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Domain;
using NoMercy.Pages.Dashboard.Admin;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Grids;
using NoMercy.Rune;
using NoMercy.Service.Dashboard;
using NoMercyQueue.Core.Interfaces;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>Each recommendations page sends the cards its source holds for its kind, and the empty state when it holds none.</summary>
[Trait("Category", "MediaPages")]
public class RecommendationsDataTests
{
    private static readonly Guid Caller = Guid.Parse("00000000-0000-4000-8000-0000000000c4");

    private sealed class KindSource(Dictionary<string, List<RecommendationDto>> byKind)
        : IRecommendationSource
    {
        public Task<List<PageCard>> For(
            Guid userId,
            string kind,
            int take,
            CancellationToken cancellationToken
        ) =>
            Task.FromResult(
                byKind
                    .GetValueOrDefault(kind, [])
                    .Select(NoMercy.Service.Dashboard.RecommendationSource.CardOf)
                    .ToList()
            );
    }

    private static RecommendationDto Recommended(int id, string title, string type) =>
        new()
        {
            Id = id,
            Title = title,
            TitleSort = title.ToLowerInvariant(),
            Type = type,
        };

    private static readonly KindSource Source = new(
        new()
        {
            [MediaTypes.MovieMediaType] =
            [
                Recommended(11, "Zulu Film", "movie"),
                Recommended(12, "Alpha Film", "movie"),
            ],
            [MediaTypes.TvMediaType] = [Recommended(21, "Show One", "tv")],
            [MediaTypes.AnimeMediaType] =
            [
                Recommended(31, "Anime One", "tv"),
                Recommended(32, "Anime Two", "tv"),
            ],
        }
    );

    private static readonly KindSource Bare = new([]);

    private static RecommendationsPageSettings Settings() =>
        new(new Mock<IConfigurationStore>().Object);

    private static ControllerContext Context(string? type = null)
    {
        ControllerContext context = PageDatabases.ContextFor(Screen.Desktop, user: Caller);
        if (type is not null)
            context.RouteData = new() { Values = { ["type"] = type } };

        return context;
    }

    private static string[] Titles(NMGrid? grid) =>
        [.. grid!.Items.Select(item => Assert.IsType<NMCard>(item.Props).Title!)];

    private static void AssertIsTheEmptyState(NMEmptyState? state)
    {
        Assert.Equal("Nothing here yet", state?.Title?.Key);
        Assert.Equal("Items will appear here when they are added.", state?.Message?.Key);
        Assert.Equal("library", state?.Icon);
    }

    [Fact]
    public async Task RecommendedMoviesPageController_Grid_HoldsTheMovieCardsInTheOrderOfTheSource()
    {
        RecommendedMoviesPageController page = new(Source, Settings())
        {
            ControllerContext = Context(),
        };

        NMGrid? grid = await page.Grid();

        Assert.Equal(["Zulu Film", "Alpha Film"], Titles(grid));
    }

    [Fact]
    public async Task RecommendedTvPageController_Grid_HoldsTheShowCards()
    {
        RecommendedTvPageController page = new(Source, Settings())
        {
            ControllerContext = Context(),
        };

        NMGrid? grid = await page.Grid();

        Assert.Equal(["Show One"], Titles(grid));
    }

    [Fact]
    public async Task RecommendedAnimePageController_Grid_HoldsTheAnimeCards()
    {
        RecommendedAnimePageController page = new(Source, Settings())
        {
            ControllerContext = Context(),
        };

        NMGrid? grid = await page.Grid();

        Assert.Equal(["Anime One", "Anime Two"], Titles(grid));
    }

    [Fact]
    public async Task RecommendedMoviesPageController_NothingToShow_IsTheEmptyStateOnlyWithoutRecommendations()
    {
        RecommendedMoviesPageController seeded = new(Source, Settings())
        {
            ControllerContext = Context(),
        };
        RecommendedMoviesPageController bare = new(Bare, Settings())
        {
            ControllerContext = Context(),
        };

        Assert.Null(await seeded.NothingToShow());
        AssertIsTheEmptyState(await bare.NothingToShow());
    }

    [Fact]
    public async Task RecommendedTvPageController_NothingToShow_IsTheEmptyStateOnlyWithoutRecommendations()
    {
        RecommendedTvPageController seeded = new(Source, Settings())
        {
            ControllerContext = Context(),
        };
        RecommendedTvPageController bare = new(Bare, Settings()) { ControllerContext = Context() };

        Assert.Null(await seeded.NothingToShow());
        AssertIsTheEmptyState(await bare.NothingToShow());
    }

    [Fact]
    public async Task RecommendedAnimePageController_NothingToShow_IsTheEmptyStateOnlyWithoutRecommendations()
    {
        RecommendedAnimePageController seeded = new(Source, Settings())
        {
            ControllerContext = Context(),
        };
        RecommendedAnimePageController bare = new(Bare, Settings())
        {
            ControllerContext = Context(),
        };

        Assert.Null(await seeded.NothingToShow());
        AssertIsTheEmptyState(await bare.NothingToShow());
    }

    [Fact]
    public async Task RecommendationListPageController_NothingToShow_IsTheEmptyStateOnlyForATypeWithoutRecommendations()
    {
        RecommendationListPageController seeded = new(Source, Settings())
        {
            ControllerContext = Context("tv"),
        };
        RecommendationListPageController bare = new(Bare, Settings())
        {
            ControllerContext = Context("tv"),
        };

        Assert.Null(await seeded.NothingToShow());
        AssertIsTheEmptyState(await bare.NothingToShow());
    }
}
