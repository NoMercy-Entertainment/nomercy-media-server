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
using NoMercy.Database;
using NoMercy.Database.Models.Common;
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

        NMTags genres = Assert.Single(
            hero!.Info.Select(item => item.Props).OfType<NMTags>(),
            tags => tags.Kind == "genre"
        );
        Assert.Equal(layout, genres.Layout);
    }

    [Theory]
    [InlineData(Screen.Phone, true)]
    [InlineData(Screen.Desktop, false)]
    public async Task InfoHero_LinksEachGenreOnThePhoneAlone(Screen screen, bool linked)
    {
        NMInfoHero? hero = await Page(screen: screen).InfoHero(CollectionId.ToString());

        NMTags genres = Assert.Single(
            hero!.Info.Select(item => item.Props).OfType<NMTags>(),
            tags => tags.Kind == "genre"
        );
        Assert.NotEmpty(genres.Items!);
        Assert.All(
            genres.Items!,
            tag =>
                Assert.Equal(
                    linked switch
                    {
                        true => $"/genres/{tag.Id}",
                        false => null,
                    },
                    tag.Link
                )
        );
    }

    [Theory]
    [InlineData(Screen.Phone, 1)]
    [InlineData(Screen.Desktop, 0)]
    public async Task InfoHero_ListsTheKeywordsOnThePhoneAlone(Screen screen, int lists)
    {
        NMInfoHero? hero = await Page(screen: screen).InfoHero(CollectionId.ToString());

        Assert.Equal(
            lists,
            hero!.Info.Select(item => item.Props)
                .OfType<NMTags>()
                .Count(tags => tags.Kind == "keyword")
        );
    }

    [Fact]
    public async Task Titles_OnAPhone_AreARowInsteadOfAGrid()
    {
        CollectionPageController page = Page(screen: Screen.Phone);
        string id = CollectionId.ToString();

        Assert.Null(await page.Grid(id));
        Assert.Equal(2, (await page.Titles(id))!.Items.Count());
    }

    // Today's phone app shows a collection's average movie length; the desktop page shows the total.
    [Theory]
    [InlineData(Screen.Phone, 6600)]
    [InlineData(Screen.Desktop, 13200)]
    public async Task InfoHero_ShowsTheLengthOfThatScreen(Screen screen, double seconds)
    {
        BudgetDatabase database = new(movies: 0, shows: 0, extra: SeedTwoLengths);
        CollectionPageController page = new(
            new TitleListQueries(database.Viewing(null)),
            new CollectionInfoQueries(database.Viewing(null))
        )
        {
            ControllerContext = PageDatabases.ContextFor(screen),
        };

        NMInfoHero? hero = await page.InfoHero(CollectionId.ToString());

        NMFacts facts = Assert.Single(hero!.Info.Select(item => item.Props).OfType<NMFacts>());
        Assert.Equal(seconds, facts.Duration);
    }

    [Fact]
    public async Task InfoHero_TakesARatingOfTheViewersCountryBeforeAnEarlierFallbackOne()
    {
        BudgetDatabase database = new(movies: 0, shows: 0, extra: SeedTwoRatings);
        CollectionPageController page = new(
            new TitleListQueries(database.Viewing(null, country: "NL")),
            new CollectionInfoQueries(database.Viewing(null, country: "NL"))
        )
        {
            ControllerContext = PageDatabases.ContextFor(Screen.Phone),
        };

        NMInfoHero? hero = await page.InfoHero(CollectionId.ToString());

        NMFacts facts = Assert.Single(hero!.Info.Select(item => item.Props).OfType<NMFacts>());
        Assert.Equal("12", facts.Certification);
    }

    private static void SeedTwoRatings(MediaContext context)
    {
        SeedTwoLengths(context);
        context.Movies.Local.Single(movie => movie.Id == 301).ReleaseDate = new(2019, 1, 1);
        context.Movies.Local.Single(movie => movie.Id == 302).ReleaseDate = new(2020, 1, 1);
        context.AddRange(
            new Certification
            {
                Id = 1,
                Iso31661 = "US",
                Rating = "PG-13",
                Meaning = "Made up",
            },
            new Certification
            {
                Id = 2,
                Iso31661 = "NL",
                Rating = "12",
                Meaning = "Made up",
            },
            new CertificationMovie { CertificationId = 1, MovieId = 301 },
            new CertificationMovie { CertificationId = 2, MovieId = 302 }
        );
    }

    private static void SeedTwoLengths(MediaContext context)
    {
        BudgetDatabase.AddMovie(context, 301, "Alpha Film", BudgetDatabase.FilmsId).Runtime = 100;
        BudgetDatabase.AddMovie(context, 302, "Charlie Film", BudgetDatabase.FilmsId).Runtime = 120;
        context.AddRange(
            new Collection
            {
                Id = CollectionId,
                Title = "Bravo Collection",
                TitleSort = "bravo collection",
                LibraryId = BudgetDatabase.FilmsId,
                Library = null!,
            },
            new CollectionMovie(CollectionId, 301),
            new CollectionMovie(CollectionId, 302)
        );
    }

    [Theory]
    [InlineData(Screen.Phone, true)]
    [InlineData(Screen.Desktop, false)]
    public async Task InfoHero_HasATrailerButtonOnThePhoneAlone(Screen screen, bool drawn)
    {
        NMInfoHero? hero = await Page(screen: screen).InfoHero(CollectionId.ToString());

        Assert.Equal(drawn, hero!.Actions!.Any(action => action.Id == "trailer"));
    }

    [Fact]
    public async Task InfoHero_OfAViewer_HasNoManagerItems()
    {
        NMInfoHero? hero = await Page().InfoHero(CollectionId.ToString());

        Assert.Equal(["watch-list"], MenuOf(hero!));
    }

    [Fact]
    public async Task InfoHero_OfAManager_ReadsAgainAddsDeletesAndEdits()
    {
        NMInfoHero? hero = await Page(rights: MediaPermissionKeys.CollectionsManage)
            .InfoHero(CollectionId.ToString());

        Assert.Equal(
            ["watch-list", "rescan", "refresh", "add-to-library", "delete", "edit"],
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
