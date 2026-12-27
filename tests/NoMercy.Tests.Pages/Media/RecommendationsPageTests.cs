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

using Moq;
using NoMercy.Api.DTOs.Media;
using NoMercy.Api.DTOs.Media.Components;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Domain;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Grids;
using NoMercy.Rune;
using NoMercy.Service.Dashboard;
using NoMercyQueue.Core.Interfaces;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>Each recommendations page holds the cards, in the order, of the endpoint it sits beside.</summary>
[Trait("Category", "MediaPages")]
public class RecommendationsPageTests
{
    private static readonly Guid Caller = Guid.Parse("00000000-0000-4000-8000-0000000000c3");

    private sealed class FixedRecommendations(List<RecommendationDto> dtos) : IRecommendationSource
    {
        public (Guid User, string Kind, int Take)? Asked { get; private set; }

        public Task<List<PageCard>> For(
            Guid userId,
            string kind,
            int take,
            CancellationToken cancellationToken
        )
        {
            Asked = (userId, kind, take);
            return Task.FromResult(dtos.Select(RecommendationSource.CardOf).ToList());
        }
    }

    private static List<RecommendationDto> Seeded(string type) =>
        [
            new()
            {
                Id = 902,
                Title = "Zulu Tides",
                TitleSort = "zulu tides",
                Overview = "A harbor story.",
                Poster = "/zulu-poster.jpg",
                Backdrop = "/zulu-backdrop.jpg",
                Type = type,
            },
            new()
            {
                Id = 417,
                Title = "Alpha Dusk",
                TitleSort = "alpha dusk",
                Poster = "/alpha-poster.jpg",
                Type = type,
            },
        ];

    private static RecommendationsPageSettings Settings(string? take = null)
    {
        Mock<IConfigurationStore> config = new();
        config.Setup(c => c.GetValue(RecommendationsPageSettings.TakeKey)).Returns(take);

        return new(config.Object);
    }

    private static RecommendationsGridPage PageFor(
        string kind,
        IRecommendationSource source,
        RecommendationsPageSettings settings
    ) =>
        (RecommendationsGridPage)(
            kind switch
            {
                MediaTypes.MovieMediaType => new RecommendedMoviesPageController(source, settings),
                MediaTypes.TvMediaType => new RecommendedTvPageController(source, settings),
                _ => new RecommendedAnimePageController(source, settings),
            }
        );

    private static RecommendationsGridPage Page(string kind, FixedRecommendations source)
    {
        RecommendationsGridPage page = PageFor(kind, source, Settings());
        page.ControllerContext = PageDatabases.ContextFor(Screen.Desktop, user: Caller);

        return page;
    }

    [Theory]
    [InlineData(MediaTypes.MovieMediaType, "library.recommended.movies")]
    [InlineData(MediaTypes.TvMediaType, "library.recommended.tv_shows")]
    [InlineData(MediaTypes.AnimeMediaType, "library.recommended.anime")]
    public async Task Grid_HoldsTheCardsOfTodaysEndpointInItsOrder(string kind, string title)
    {
        List<RecommendationDto> today = Seeded(kind);
        FixedRecommendations source = new(today);

        NMGrid? grid = await Page(kind, source).Grid();

        Assert.NotNull(grid);
        Assert.Equal(title, grid.Title?.Key);
        Assert.Equal(
            [.. today.Select(rec => new CardData(rec).Link.ToString())],
            [.. grid.Items.Select(item => Assert.IsType<NMCard>(item.Props).Link ?? "")]
        );
        Assert.Equal(
            [.. today.Select(rec => (rec.Title, rec.Poster, rec.Backdrop, rec.Overview, rec.Type))],
            [
                .. grid.Items.Select(item =>
                {
                    NMCard card = Assert.IsType<NMCard>(item.Props);
                    return (card.Title, card.Poster, card.Backdrop, card.Overview, card.Kind);
                }),
            ]
        );
        Assert.Equal((Caller, kind, RecommendationsPageSettings.DefaultTake), source.Asked);
    }

    [Fact]
    public async Task NothingToShow_OfAUserWithNoRecommendations_IsTheEmptyState()
    {
        FixedRecommendations source = new([]);

        NMEmptyState? empty = await Page(MediaTypes.MovieMediaType, source).NothingToShow();

        Assert.NotNull(empty);
        Assert.Null(await Page(MediaTypes.MovieMediaType, source).Grid());
    }

    [Fact]
    public void Settings_TakeFollowsTheStoredNumberOrFallsBackToTodaysDefault()
    {
        Assert.Equal(200, Settings().Take);
        Assert.Equal(40, Settings("40").Take);
        Assert.Equal(200, Settings("0").Take);
    }

    [Fact]
    public async Task Grid_AsksForTheStoredTake()
    {
        FixedRecommendations source = new(Seeded(MediaTypes.TvMediaType));
        RecommendationsGridPage page = PageFor(MediaTypes.TvMediaType, source, Settings("40"));
        page.ControllerContext = PageDatabases.ContextFor(Screen.Desktop, user: Caller);

        await page.Grid();

        Assert.Equal(40, source.Asked!.Value.Take);
    }

    [Fact]
    public void Grid_ReloadsWhenTheLibraryChanges()
    {
        Assert.Equal(
            ["Grid", "LetterBar", "NothingToShow", "SectionPills"],
            [
                .. typeof(RecommendedMoviesPageController)
                    .GetMethods()
                    .Where(method =>
                        method
                            .GetCustomAttributes(inherit: true)
                            .OfType<IUpdateRule>()
                            .Any(rule => rule.Rule.When == "changed" && rule.Rule.Data == "Library")
                    )
                    .Select(method => method.Name)
                    .Order(),
            ]
        );
    }
}
