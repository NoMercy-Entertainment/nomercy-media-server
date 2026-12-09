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
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json.Linq;
using NoMercy.Api.Components;
using NoMercy.Api.Controllers.V1.Media;
using NoMercy.Api.Services;
using NoMercy.Data.Repositories;
using NoMercy.Kit.Own;
using NoMercy.Rune;
using Xunit;
using Library = NoMercy.Database.Models.Libraries.Library;

namespace NoMercy.Tests.Api.Media;

/// <summary>Each slot of the Rune home page, from the same repository data as today's /home.</summary>
[Trait("Category", "Home")]
public class HomePageSlotTests
{
    internal static HomePageController PageFor(
        Screen screen,
        bool empty = false,
        bool manager = false,
        IReadOnlyList<Library>? libraries = null,
        string language = "en"
    )
    {
        HomeParallelData parallel = empty
            ? new([], [], libraries?.ToList() ?? [], 0, 0, 0)
            : new(
                [],
                [new() { Id = 28, Name = "Action", MovieIds = [11] }],
                [HomeGoldenTests.TestLibrary()],
                0,
                1,
                0
            );

        HomeService service = HomeGoldenTests.ServiceWith(
            parallel,
            HomeGoldenTests.TestLibrary(),
            withMovie: !empty
        );

        HashSet<Permission> permissions = manager ? [Permission.Moderator] : [];
        ClientInfo client = new(
            new(Guid.Parse("00000000-0000-4000-8000-000000000001"), permissions),
            new(screen, Input.Touch, new HashSet<string>()),
            language,
            "US"
        );

        ServiceCollection services = new();
        services.AddSingleton(client);

        return new(service)
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() } },
        };
    }

    [Fact]
    public async Task NothingToShow_NoLibraries_SaysSoToAnyone()
    {
        NMEmptyState? state = await PageFor(Screen.Phone, empty: true).NothingToShow();

        Assert.Equal("No libraries yet", state?.Title?.Key);
        Assert.Equal("Ask the server owner to add a library.", state?.Message?.Key);
    }

    [Fact]
    public async Task NothingToShow_NoLibrariesForAManager_OffersToCreateOne()
    {
        NMEmptyState? state = await PageFor(Screen.Phone, empty: true, manager: true).NothingToShow();

        Assert.Equal("Create your first library to get started.", state?.Message?.Key);
    }

    [Fact]
    public async Task NothingToShow_ScanningLibrary_SaysItIsScanning()
    {
        NMEmptyState? state = await PageFor(Screen.Phone, empty: true, libraries: [HomeGoldenTests.TestLibrary()])
            .NothingToShow();

        Assert.Equal("Scanning your libraries", state?.Title?.Key);
    }

    [Fact]
    public async Task NothingToShow_WithTitles_IsEmpty() =>
        Assert.Null(await PageFor(Screen.Phone).NothingToShow());

    [Fact]
    public async Task HomeCard_WithATitle_IsTheHomeCardOfThatTitle()
    {
        NMHomeCard? card = await PageFor(Screen.Phone).HomeCard();

        Assert.Equal("Test Film", card?.Title);
        Assert.Equal("/movie/11", card?.Link);
    }

    [Fact]
    public async Task Hero_WithATitle_IsTheHeroOfThatTitle()
    {
        NMHero? hero = await PageFor(Screen.Tv).Hero();

        Assert.Equal("Test Film", hero?.Title);
        Assert.Equal("/backdrop.jpg", hero?.Backdrop);
    }

    [Theory]
    [InlineData(Screen.Phone, "HomeCard")]
    [InlineData(Screen.Tablet, "HomeCard")]
    [InlineData(Screen.Desktop, "HomeCard")]
    [InlineData(Screen.Tv, "Hero")]
    public void HeroSlots_AreChosenByTheScreen(Screen screen, string slotName)
    {
        foreach (string name in new[] { "HomeCard", "Hero" })
        {
            ShowForAttribute fits = typeof(HomePageController)
                .GetMethod(name)!
                .GetCustomAttributes(typeof(ShowForAttribute), false)
                .Cast<ShowForAttribute>()
                .Single();
            ClientInfo client = new(new(Guid.NewGuid(), new HashSet<Permission>()), new(screen, Input.Touch, new HashSet<string>()), "en", "US");

            Assert.Equal(name == slotName, fits.Fits(client));
        }
    }

    [Fact]
    public async Task ContinueWatching_ForANewUser_IsAnEmptyRow()
    {
        NMCarousel row = await PageFor(Screen.Phone).ContinueWatching();

        Assert.Equal("Continue watching", row.Title?.Key);
        Assert.True(row.Title?.Translate);
        Assert.Empty(row.Items);
    }

    [Fact]
    public async Task Genres_WithATitle_IsOneRowWithItsCard()
    {
        IEnumerable<NMCarousel> rows = await PageFor(Screen.Phone).Genres();

        NMCarousel row = Assert.Single(rows);
        Assert.Equal("Action", row.Title?.Key);
        Assert.False(row.Title?.Translate);
        Assert.Equal("/genres/28", row.MoreLink);
        Assert.Single(row.Items);
    }

    // Today's web home writes "See all" next to a row title; the page sends the words as a key the app translates.
    [Fact]
    public async Task Genres_WithATitle_ItsRowCarriesTheSeeAllWordsAsAKey()
    {
        NMCarousel row = Assert.Single(await PageFor(Screen.Desktop).Genres());

        Assert.Equal("See all", row.MoreLinkText?.Key);
        Assert.True(row.MoreLinkText?.Translate);
        Assert.Contains("See all", HomePageController.Words);
    }

    // Today's TV and cast homes end a row with a "Show All" card.
    [Theory]
    [InlineData(Screen.Tv)]
    [InlineData(Screen.Cast)]
    public async Task Genres_OnATvScreen_ItsRowCarriesTheShowAllWords(Screen screen)
    {
        NMCarousel row = Assert.Single(await PageFor(screen).Genres());

        Assert.Equal("Show All", row.MoreLinkText?.Key);
        Assert.Contains("Show All", HomePageController.Words);
    }

    [Fact]
    public async Task Genres_WithATitle_ItsCardCarriesTheOverviewForTheHero()
    {
        IEnumerable<NMCarousel> rows = await PageFor(Screen.Tv).Genres();

        NMCard card = Assert.IsType<NMCard>(Assert.Single(Assert.Single(rows).Items).Props);
        Assert.Equal("A made-up film.", card.Overview);
    }

    [Fact]
    public async Task LatestInLibraries_OnADesktop_IsOneRowPerLibrary()
    {
        IEnumerable<NMCarousel> rows = await PageFor(Screen.Desktop).LatestInLibraries();

        NMCarousel row = Assert.Single(rows);
        Assert.Equal("Latest in {library}", row.Title?.Key);
        Assert.Equal("Films", JObject.FromObject(row.Title!.Values!)["library"]?.Value<string>());
        Assert.Single(row.Items);
    }
}
