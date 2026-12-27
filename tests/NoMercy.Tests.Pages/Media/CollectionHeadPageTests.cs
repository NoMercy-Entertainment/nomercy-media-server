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

using NoMercy.Authorization;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Queries.Collections;
using NoMercy.Database.Queries.Titles;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Grids;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The collection page holds the hero and the people of the collection, and nothing for a user without access.</summary>
[Trait("Category", "MediaPages")]
public class CollectionHeadPageTests
{
    private const int CollectionId = 601;

    private static readonly BudgetDatabase Database = GridPageCatalog.Catalog;

    private static CollectionPageController Page(
        Guid? user = null,
        Screen screen = Screen.Desktop,
        params string[] rights
    ) =>
        new(
            new TitleListQueries(Database.Viewing(user)),
            new CollectionInfoQueries(Database.Viewing(user))
        )
        {
            ControllerContext = PageDatabases.ContextFor(screen, user: user, rights: rights),
        };

    private static List<string> Ids(NMCarousel? row) =>
        [
            .. row?.Items.Select(item => Assert.IsType<NMCard>(item.Props).Link ?? "")
                .Select(link => link[(link.LastIndexOf('/') + 1)..])
                ?? [],
        ];

    [Fact]
    public async Task Cast_HoldsThePeopleOfTodaysEndpoint()
    {
        Collection? today = await new CollectionQueries(Database).GetCollectionAsync(
            BudgetDatabase.Caller,
            CollectionId,
            "en",
            "US"
        );
        List<string> expected =
        [
            .. today!
                .CollectionMovies.SelectMany(part => part.Movie.Cast)
                .Select(cast => cast.PersonId.ToString())
                .Distinct()
                .Order(),
        ];

        List<string> shown = [.. Ids(await Page().Cast(CollectionId.ToString())).Order()];

        Assert.Equal(["7002"], expected);
        Assert.Equal(expected, shown);
    }

    [Fact]
    public async Task InfoHero_ShowsTheYearsAndTheCountOfItsMovies()
    {
        NMInfoHero? hero = await Page().InfoHero(CollectionId.ToString());

        NMFacts facts = Assert.Single(hero!.Info.Select(item => item.Props).OfType<NMFacts>());
        Assert.Equal((2019, 2020, 2), (facts.Year, facts.LastYear, facts.Total));
        Assert.Null(await Page().InfoHero("999"));
    }

    // Today's desktop page draws the genres as chips across the page; the phone keeps its own row.
    [Theory]
    [InlineData(Screen.Desktop, "chips")]
    [InlineData(Screen.Phone, null)]
    public async Task InfoHero_LaysTheGenresOutPerScreen(Screen screen, string? layout)
    {
        NMInfoHero? hero = await Page(screen: screen).InfoHero(CollectionId.ToString());

        NMTags genres = Assert.Single(hero!.Info.Select(item => item.Props).OfType<NMTags>());
        Assert.Equal(layout, genres.Layout);
    }

    [Fact]
    public async Task InfoHero_OfAViewer_HasNoManagerItems()
    {
        NMInfoHero? hero = await Page().InfoHero(CollectionId.ToString());

        Assert.Contains(hero!.Actions!, action => action.Id == "watch-list");
        Assert.DoesNotContain(hero.Actions!, action => action.Id == "manage");
    }

    [Fact]
    public async Task InfoHero_OfAManager_ReadsAgainAddsDeletesAndEdits()
    {
        NMInfoHero? hero = await Page(rights: MediaPermissionKeys.CollectionsManage)
            .InfoHero(CollectionId.ToString());

        Assert.Equal(
            ["rescan", "refresh", "add-to-library", "delete", "edit"],
            MenuOf(hero!)
        );
    }

    private static IEnumerable<string> MenuOf(NMInfoHero hero) =>
        hero.Actions!.Single(action => action.Id == "manage").Action.Items!.Select(item => item.Id);

    [Fact]
    public async Task ACallerWithoutTheLibrary_GetsNoHeroNoCastAndNoCrew()
    {
        CollectionPageController page = Page(Guid.NewGuid());
        string id = CollectionId.ToString();

        Assert.Null(await page.InfoHero(id));
        Assert.Empty(Ids(await page.Cast(id)));
        Assert.Empty(Ids(await page.Crew(id)));
    }
}
