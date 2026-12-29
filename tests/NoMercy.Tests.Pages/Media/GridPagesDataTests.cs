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
using NoMercy.Database.Queries.Anime;
using NoMercy.Database.Queries.Genres;
using NoMercy.Database.Queries.Music;
using NoMercy.Database.Queries.Overview;
using NoMercy.Database.Queries.People;
using NoMercy.Database.Queries.Playlists;
using NoMercy.Database.Queries.Titles;
using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Grids;
using NoMercy.Rune;
using NoMercy.Rune.Engine;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>
/// The empty state of every grid page: it shows when the page has no card and is left out when it has one.
/// Each page reads a seeded database that holds its cards and an empty database that holds none.
/// </summary>
[Trait("Category", "Catalog")]
public class GridPagesDataTests
{
    private static readonly BudgetDatabase Catalog = GridPageCatalog.Catalog;

    private static readonly BudgetDatabase Titles = GridPageDatabases.Titles;

    private static readonly TitleListQueries GroupTitles = new(Catalog.Viewing());

    private static readonly AnimeGroupQueries Groups = new(Catalog.Viewing());

    private static readonly BudgetDatabase Lists = MediaPageCatalog.Catalog;

    private static readonly BudgetDatabase Nothing = new(movies: 0, shows: 0);

    private static ControllerContext Context() => PageDatabases.ContextFor(Screen.Desktop);

    private static void AssertIsTheEmptyState(
        NMEmptyState? state,
        string title = "library.base.nothing_yet",
        string icon = "library"
    )
    {
        Assert.Equal(title, state?.Title?.Key);
        Assert.Equal($"{title}_message", state?.Message?.Key);
        Assert.Equal(icon, state?.Icon);
    }

    [Fact]
    public async Task GenresPageController_NothingToShow_IsTheEmptyStateOnlyWithoutGenres()
    {
        GenresPageController seeded = new(new GenreQueries(Catalog.Viewing()))
        {
            ControllerContext = Context(),
        };
        GenresPageController bare = new(new GenreQueries(Nothing.Viewing()))
        {
            ControllerContext = Context(),
        };

        Assert.Null(await seeded.NothingToShow());
        AssertIsTheEmptyState(await bare.NothingToShow());
    }

    [Fact]
    public async Task GenresPageController_WithoutGenresOnAPhone_WritesTodaysOneLineAndNoLetters()
    {
        GenresPageController bare = new(new GenreQueries(Nothing.Viewing()))
        {
            ControllerContext = PageDatabases.ContextFor(Screen.Phone),
        };

        NMEmptyState? empty = await bare.NothingToShow();

        Assert.Equal("library.base.no_titles_yet", empty?.Title?.Key);
        Assert.Null(empty?.Message);
        Assert.Equal(GenresPageController.NoIcon, empty?.Icon);
        NMLetterIndex? bar = await bare.LetterBar();
        List<LetterEntry> letters = Assert.IsType<List<LetterEntry>>(bar?.Letters);
        Assert.DoesNotContain(letters, letter => letter.Enabled is true);
    }

    [Fact]
    public async Task GenresPageController_OnAPhone_HasItsTabsAndLettersAboveTheGrid()
    {
        GenresPageController page = new(new GenreQueries(Catalog.Viewing()))
        {
            ControllerContext = PageDatabases.ContextFor(Screen.Phone),
        };
        page.HttpContext.Request.Path = "/api/v1/pages/genres";
        PageRenderer renderer = (PageRenderer)
            page.HttpContext.RequestServices.GetService(typeof(PageRenderer))!;

        PageAnswer answer = await renderer.WholePage(page, new Dictionary<string, object?>());

        Assert.Equal(
            ["SectionPills", "LetterBar"],
            answer.Slots.Take(2).Select(slot => slot.Link[(slot.Link.LastIndexOf('/') + 1)..])
        );
    }

    [Fact]
    public async Task PeoplePageController_NothingToShow_IsTheEmptyStateOnlyWithoutPeople()
    {
        PeoplePageController seeded = new(new PeopleQueries(Catalog.Viewing()))
        {
            ControllerContext = Context(),
        };
        PeoplePageController bare = new(new PeopleQueries(Nothing.Viewing()))
        {
            ControllerContext = Context(),
        };

        Assert.Null(await seeded.NothingToShow());
        AssertIsTheEmptyState(await bare.NothingToShow());
    }

    [Fact]
    public async Task AnimeThemesPageController_WithoutThemes_DrawsABlankPage()
    {
        AnimeThemesPageController bare = new(new AnimeGroupQueries(Nothing.Viewing()))
        {
            ControllerContext = Context(),
        };

        Assert.Empty(GridPageDatabases.Ids(await bare.Grid()));
        Assert.Null(await bare.NothingToShow());
    }

    [Fact]
    public async Task AnimeDemographicsPageController_WithoutDemographics_DrawsABlankPage()
    {
        AnimeDemographicsPageController bare = new(new AnimeGroupQueries(Nothing.Viewing()))
        {
            ControllerContext = Context(),
        };

        Assert.Empty(GridPageDatabases.Ids(await bare.Grid()));
        Assert.Null(await bare.NothingToShow());
    }

    [Fact]
    public async Task AnimeSeasonsPageController_WithoutSeasons_DrawsABlankPage()
    {
        AnimeSeasonsPageController bare = new(new AnimeGroupQueries(Nothing.Viewing()))
        {
            ControllerContext = Context(),
        };

        Assert.Empty(GridPageDatabases.Ids(await bare.Grid()));
        Assert.Null(await bare.NothingToShow());
    }

    [Fact]
    public async Task GenrePageController_NothingToShow_IsTheEmptyStateOnlyForAGenreWithoutTitles()
    {
        GenrePageController PageOf() =>
            new(new TitleListQueries(Catalog.Viewing())) { ControllerContext = Context() };

        Assert.Null(await PageOf().NothingToShow("28"));
        AssertIsTheEmptyState(await PageOf().NothingToShow("999"));
    }

    [Fact]
    public async Task AnimeThemePageController_NothingToShow_IsTheEmptyStateOnlyForAThemeWithoutTitles()
    {
        AnimeThemePageController PageOf() =>
            new(GroupTitles, Groups) { ControllerContext = Context() };

        Assert.Null(await PageOf().NothingToShow("1"));
        AssertIsTheEmptyState(await PageOf().NothingToShow("999"));
    }

    [Fact]
    public async Task AnimeDemographicPageController_NothingToShow_IsTheEmptyStateOnlyForADemographicWithoutTitles()
    {
        AnimeDemographicPageController PageOf() =>
            new(GroupTitles, Groups) { ControllerContext = Context() };

        Assert.Null(await PageOf().NothingToShow("1"));
        AssertIsTheEmptyState(await PageOf().NothingToShow("999"));
    }

    [Fact]
    public async Task AnimeSeasonPageController_NothingToShow_IsTheEmptyStateOnlyForASeasonWithoutTitles()
    {
        AnimeSeasonPageController PageOf() =>
            new(GroupTitles, Groups) { ControllerContext = Context() };

        Assert.Null(await PageOf().NothingToShow("1"));
        AssertIsTheEmptyState(await PageOf().NothingToShow("999"));
    }

    [Fact]
    public async Task CollectionPageController_NothingToShow_IsTheEmptyStateOnlyForACollectionWithoutTitles()
    {
        CollectionPageController PageOf() =>
            new(
                new TitleListQueries(Catalog.Viewing()),
                new CollectionInfoQueries(Catalog.Viewing())
            )
            {
                ControllerContext = Context(),
            };

        Assert.Null(await PageOf().NothingToShow("601"));
        AssertIsTheEmptyState(await PageOf().NothingToShow("999"));
    }

    [Fact]
    public async Task SpecialPageController_NothingToShow_IsTheEmptyStateOnlyForASpecialWithoutTitles()
    {
        SpecialPageController PageOf() =>
            new(new TitleListQueries(Catalog.Viewing()), new SpecialInfoQueries(Catalog.Viewing()))
            {
                ControllerContext = Context(),
            };

        Assert.Null(await PageOf().NothingToShow(GridPageCatalog.SpecialId.ToString()));
        AssertIsTheEmptyState(
            await PageOf().NothingToShow(GridPageCatalog.EmptySpecialId.ToString())
        );
    }

    [Fact]
    public async Task SearchPageController_NothingToShow_IsTheEmptyStateOnlyForAQueryNothingMatches()
    {
        SearchPageController PageOf() =>
            new(new TitleSearchQueries(Catalog.Viewing()), new MusicSearchQueries(Catalog))
            {
                ControllerContext = Context(),
            };

        Assert.Null(await PageOf().NothingToShow("Alpha"));
        AssertIsTheEmptyState(await PageOf().NothingToShow("qqqq"));
    }

    [Fact]
    public async Task SpecialPageController_InfoHero_NamesTheSpecial_AndIsNothingForAnUnknownOne()
    {
        async Task<NMInfoHero?> HeroOf(string id) =>
            await new SpecialPageController(
                new TitleListQueries(Catalog.Viewing()),
                new SpecialInfoQueries(Catalog.Viewing())
            )
            {
                ControllerContext = Context(),
            }.InfoHero(id);

        NMInfoHero? hero = await HeroOf(GridPageCatalog.SpecialId.ToString());

        Assert.Equal("Made Up Special", Assert.IsType<NMTitle>(hero?.Title?.Props).Name);
        Assert.Null(await HeroOf(Ulid.NewUlid().ToString()));
        Assert.Null(await HeroOf("not-a-ulid"));
    }

    [Fact]
    public async Task CollectionsPageController_NothingToShow_IsTheEmptyStateOnlyWithoutCollections()
    {
        CollectionsPageController seeded = new(new OverviewQueries(Titles.Viewing()))
        {
            ControllerContext = Context(),
        };
        CollectionsPageController bare = new(new OverviewQueries(Nothing.Viewing()))
        {
            ControllerContext = Context(),
        };

        Assert.Null(await seeded.NothingToShow());
        AssertIsTheEmptyState(await bare.NothingToShow());
    }

    [Fact]
    public async Task FavoritesPageController_NothingToShow_IsTheEmptyStateOnlyWithoutFavorites()
    {
        FavoritesPageController seeded = new(new OverviewQueries(Titles.Viewing()))
        {
            ControllerContext = Context(),
        };
        FavoritesPageController bare = new(new OverviewQueries(Nothing.Viewing()))
        {
            ControllerContext = Context(),
        };

        Assert.Null(await seeded.NothingToShow());
        AssertIsTheEmptyState(
            await bare.NothingToShow(),
            title: "library.base.no_favorites_yet",
            icon: "heart"
        );
        Assert.Equal("library.base.favorites", bare.Title().Title?.Key);
    }

    [Fact]
    public async Task ListsPageController_NothingToShow_IsTheEmptyStateOnlyWithoutLists()
    {
        ListsPageController seeded = new(new OverviewQueries(Lists.Viewing()))
        {
            ControllerContext = Context(),
        };
        ListsPageController bare = new(new OverviewQueries(Nothing.Viewing()))
        {
            ControllerContext = Context(),
        };

        Assert.Null(await seeded.NothingToShow());
        AssertIsTheEmptyState(
            await bare.NothingToShow(),
            title: "library.base.no_lists_yet",
            icon: "list"
        );
        Assert.Equal("library.base.my_lists", bare.Title().Title?.Key);
    }

    [Fact]
    public async Task ListsPageController_NothingToShow_IsOnlyTheTitleOnAPhone()
    {
        ListsPageController bare = new(new OverviewQueries(Nothing.Viewing()))
        {
            ControllerContext = PageDatabases.ContextFor(Screen.Phone),
        };

        NMEmptyState? empty = await bare.NothingToShow();

        Assert.NotNull(empty);
        Assert.Equal("library.base.no_lists_yet", empty.Title?.Key);
        Assert.Null(empty.Message);
        Assert.Equal(ListsPageController.NoIcon, empty.Icon);
    }

    [Fact]
    public async Task ListsPageController_Grid_StartsWithTheCreateTileOnATv()
    {
        ListsPageController PageOver(BudgetDatabase lists) =>
            new(new OverviewQueries(lists.Viewing()))
            {
                ControllerContext = PageDatabases.ContextFor(Screen.Tv),
            };
        ListsPageController bare = PageOver(Nothing);

        NMGrid? seeded = await PageOver(Lists).Grid();
        NMGrid? empty = await bare.Grid();

        Assert.Equal(
            ["NMActionTile", "NMCard"],
            (seeded?.Items ?? []).Select(item => item.Component).Distinct()
        );
        Assert.Equal(
            ["NMActionTile", "NMEmptyState"],
            (empty?.Items ?? []).Select(item => item.Component)
        );
        Assert.Null(await bare.NothingToShow());
        Assert.Null(bare.Title().Actions);
    }

    [Fact]
    public async Task ListPageController_BigPicture_HoldsTheNameAndTheTwoButtonsOnATv()
    {
        string id = MediaPageCatalog.ListId.ToString();
        ListPageController page = new(new PlaylistItemQueries(Lists.Viewing()))
        {
            ControllerContext = PageDatabases.ContextFor(Screen.Tv),
        };

        NMHero? hero = await page.BigPicture(id);
        NMInfoHero? buttons = await page.Buttons(id);

        Assert.Equal(("Weekend", true), (hero?.Title, hero?.IsFixed));
        Assert.Equal(
            [ListActions.EditId, ListActions.DeleteId],
            (buttons?.Actions ?? []).Select(action => action.Id)
        );
    }

    [Fact]
    public async Task ListPageController_NothingToShow_IsTheEmptyStateOnlyForAListOfAnotherUser()
    {
        ListPageController PageOf() =>
            new(new PlaylistItemQueries(Lists.Viewing())) { ControllerContext = Context() };

        Assert.Null(await PageOf().NothingToShow(MediaPageCatalog.ListId.ToString()));
        AssertIsTheEmptyState(
            await PageOf().NothingToShow(MediaPageCatalog.ForeignListId.ToString()),
            title: "library.base.list_is_empty",
            icon: "list"
        );
    }
}
