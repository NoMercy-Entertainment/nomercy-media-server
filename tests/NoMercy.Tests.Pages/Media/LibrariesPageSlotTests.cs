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

using System.Reflection;
using Moq;
using NoMercy.Database.Queries.Anime;
using NoMercy.Database.Queries.Genres;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Database.Queries.Overview;
using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.Pages.Frame;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Libraries;
using NoMercy.Rune;
using NoMercy.Tests.Api.Media;
using NoMercy.Tests.Database.Queries.Anime;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>Each slot of the two Rune library pages, from made-up databases.</summary>
[Trait("Category", "Libraries")]
public class LibrariesPageSlotTests
{
    private const string Films = "01JZ0000000000000000000001";

    internal static Microsoft.AspNetCore.Mvc.ControllerContext ContextFor(
        Screen screen,
        string language = "en"
    ) => PageDatabases.ContextFor(screen, language);

    // More titles than today's /libraries/mobile shows before it sends a row to the letter page.
    private static readonly BudgetDatabase BigLibrary = new(movies: 501, shows: 0);

    // No stored order: each anime row uses the default order of its kind. Read only, so shared.
    private static readonly AnimeGroupQueriesTests.SettingsDatabase NoSettings = new();

    /// <summary>The overview over <paramref name="database"/>, by default <see cref="PageDatabases.Libraries"/>.</summary>
    internal static LibrariesPageController Overview(Screen screen, BudgetDatabase? database = null)
    {
        BudgetDatabase source = database ?? PageDatabases.Libraries;

        return new(
            new LibraryQueries(source.Viewing()),
            new OverviewQueries(source.Viewing()),
            new GenreQueries(source.Viewing()),
            new AnimeGroupQueries(source.Viewing()),
            new AnimeCarouselSettings(NoSettings),
            TimeProvider.System
        )
        {
            ControllerContext = ContextFor(screen),
        };
    }

    internal static LibraryPageController OneLibraryIn(Screen screen, string language)
    {
        LibraryPageController page = OneLibrary(screen);
        page.ControllerContext = ContextFor(screen, language);

        return page;
    }

    // One made-up film and one made-up show; the empty library has neither. Read only, so shared.
    private static readonly BudgetDatabase OneFilmOneShow = new(movies: 1, shows: 1);
    private static readonly BudgetDatabase NoTitles = new(movies: 0, shows: 0);

    internal static LibraryPageController EmptyLibraryIn(Screen screen) =>
        OneLibrary(screen, empty: true);

    private static LibraryPageController OneLibrary(Screen screen, bool empty = false) =>
        new(
            new LibraryQueries(
                (
                    empty switch
                    {
                        true => NoTitles,
                        false => OneFilmOneShow,
                    }
                ).Viewing()
            ),
            new(Mock.Of<NoMercy.Events.IEventBus>()),
            new TwoLibraries()
        )
        {
            ControllerContext = ContextFor(screen),
        };

    // The frame facts of a user with the films library and one more video library.
    internal sealed class TwoLibraries : IFrameFacts
    {
        public Task<FrameFacts> ReadAsync(Guid userId, string language, CancellationToken ct) =>
            Task.FromResult(
                new FrameFacts(
                    FrameViewer.User,
                    OpticalAccess: false,
                    [
                        new("01SHOWS", "Shows", "tv", 1),
                        new(LibrariesGoldenTests.FilmsId.ToString(), "Films", "movie", 2),
                    ],
                    HasAnime: false,
                    HasPlayableDisc: false,
                    HasDiscDrive: false,
                    DistributedEncoding: false,
                    []
                )
            );
    }

    // Today's phone bar: the video libraries in the owner's order, then the pages they make meaningful.
    [Fact]
    public async Task Tabs_AreTheLibrarySectionOfTheFrame_WithTheOpenLibraryActive()
    {
        NMSectionTabs tabs = await OneLibrary(Screen.Phone).Tabs(LibrariesGoldenTests.FilmsId);

        List<TabItem> items = Assert.IsType<List<TabItem>>(tabs.Items);
        Assert.Equal(
            [
                "/libraries/01SHOWS",
                $"/libraries/{LibrariesGoldenTests.FilmsId}",
                "/collection",
                "/specials",
                "/genres",
                "/favorites",
                "/lists",
            ],
            items.Select(tab => tab.Link)
        );
        Assert.Equal("Films", items[1].Label.Key);
        Assert.Equal($"/libraries/{LibrariesGoldenTests.FilmsId}", tabs.Active);
        Assert.Equal("nav.libraries", tabs.AriaLabel?.Key);
    }

    // Each pill carries the icon the frame's menu shows for the same entry.
    [Fact]
    public async Task Tabs_CarryTheIconOfTheSameEntryInTheFramesMenu()
    {
        NMSectionTabs tabs = await OneLibrary(Screen.Phone).Tabs(LibrariesGoldenTests.FilmsId);
        FrameFacts facts = await new TwoLibraries().ReadAsync(
            Guid.Empty,
            "en",
            CancellationToken.None
        );

        List<TabItem> items = Assert.IsType<List<TabItem>>(tabs.Items);
        Assert.All(items, tab => Assert.False(string.IsNullOrWhiteSpace(tab.Icon)));
        Assert.Equal(
            AppFrame.LibraryEntries(facts).Select(entry => entry.Icon),
            items.Select(tab => tab.Icon)
        );
    }

    [Theory]
    [InlineData(Screen.Phone, true)]
    [InlineData(Screen.Tablet, true)]
    [InlineData(Screen.Desktop, false)]
    [InlineData(Screen.Tv, false)]
    [InlineData(Screen.Cast, false)]
    public void Tabs_AreForTheScreensThatDrawThePillsToday(Screen screen, bool shown) =>
        Assert.Equal(shown, Fits(typeof(LibraryPageController), "Tabs", screen));

    [Fact]
    public async Task Index_HasEveryLetter_AndOnlyALetterWithATitleIsEnabled()
    {
        NMLetterIndex? index = await OneLibrary(Screen.Desktop)
            .Index(LibrariesGoldenTests.FilmsId);

        List<LetterEntry> letters = Assert.IsType<List<LetterEntry>>(index?.Letters);
        Assert.Equal(27, letters.Count);
        Assert.Equal(
            ["F", "S"],
            letters.Where(letter => letter.Enabled is true).Select(letter => letter.Letter)
        );
        Assert.Equal($"/libraries/{LibrariesGoldenTests.FilmsId}/letter/_", letters[0].Link);
        Assert.Equal($"/libraries/{LibrariesGoldenTests.FilmsId}/letter/F", letters[6].Link);
    }

    // The made-up library has titles under two letters; today a phone hides the bar at ten or fewer.
    [Theory]
    [InlineData(Screen.Phone)]
    [InlineData(Screen.Tablet)]
    public async Task Index_OfAShortLibraryOnAHandScreen_IsLeftOut(Screen screen) =>
        Assert.Null(await OneLibrary(screen).Index(LibrariesGoldenTests.FilmsId));

    [Theory]
    [InlineData(Screen.Phone, true)]
    [InlineData(Screen.Tablet, true)]
    [InlineData(Screen.Desktop, true)]
    [InlineData(Screen.Tv, false)]
    [InlineData(Screen.Cast, false)]
    public void Index_IsForTheScreensThatDrawTheLetterIndexToday(Screen screen, bool shown) =>
        Assert.Equal(shown, Fits(typeof(LibraryPageController), "Index", screen));

    private static LibraryLetterPageController OneLetter(Screen screen) =>
        new(new LibraryQueries(OneFilmOneShow.Viewing()), new TwoLibraries())
        {
            ControllerContext = ContextFor(screen),
        };

    // The rows of a slot as the engine sends them to a screen: each fitted by the kit, the left-out ones gone.
    private static List<NMCarousel> Sent(IEnumerable<NMCarousel> rows, Screen screen) =>
        [.. rows.Select(row => PageDatabases.AsSent(row, screen)).OfType<NMCarousel>()];

    internal static bool Fits(Type page, string slot, Screen screen) =>
        page.GetMethod(slot)!
            .GetCustomAttribute<ShowForAttribute>()!
            .Fits(
                new(
                    new(Guid.NewGuid().ToString(), new HashSet<string>()),
                    new(screen, Input.Touch, new HashSet<string>()),
                    "en",
                    "US"
                )
            );

    // Today's /libraries/mobile leaves the music libraries out and links a row to its library.
    [Theory]
    [InlineData(Screen.Phone)]
    [InlineData(Screen.Tablet)]
    [InlineData(Screen.Desktop)]
    public async Task Libraries_OnATouchOrDesktopScreen_IsOneRowPerVideoLibrary(Screen screen)
    {
        NMCarousel row = Assert.Single(
            Sent(await Overview(screen, OneFilmOneShow).Libraries(), screen)
        );

        Assert.Equal("Films", row.Title?.Key);
        Assert.False(row.Title?.Translate);
        Assert.Equal($"/libraries/{Films}", row.MoreLink);
        Assert.Equal("components.carousel.see_all", row.MoreLinkText?.Key);
        Assert.True(row.MoreLinkText?.Translate);
        Assert.Equal(
            ["Film 0001", "Show 0001"],
            row.Items.Select(item => Assert.IsType<NMCard>(item.Props).Title)
        );
    }

    // A library of more titles than the titles-per-page setting links to its letter page.
    [Fact]
    public async Task Libraries_OnAPhone_ABigLibraryLinksToItsLetterPage()
    {
        NMCarousel row = Assert.Single(await Overview(Screen.Phone, BigLibrary).Libraries());

        Assert.Equal($"/libraries/{Films}/letter/A", row.MoreLink);
    }

    // Today's /libraries/tv has every library and ends a row with a "Show All" card.
    [Theory]
    [InlineData(Screen.Tv)]
    [InlineData(Screen.Cast)]
    public async Task Libraries_OnATvScreen_HasEveryLibrary(Screen screen)
    {
        // The made-up Songs library has no cards, so the TV kit leaves its row out when sent.
        List<NMCarousel> rows = [.. await Overview(screen, BigLibrary).Libraries()];

        NMCarousel films = Assert.Single(Sent(rows, screen));

        Assert.Equal(["Films", "Songs"], rows.Select(row => row.Title?.Key));
        Assert.Equal($"/libraries/{Films}", films.MoreLink);
        Assert.Equal("components.carousel.show_all", films.MoreLinkText?.Key);
    }

    [Fact]
    public async Task Sections_OnAPhone_AreTheFourRowsOfTodayInOrder()
    {
        List<NMCarousel> rows = [.. await Overview(Screen.Phone).Sections()];

        Assert.Equal(
            [
                "library.base.favorites",
                "library.base.my_lists",
                "library.base.collections",
                "library.base.specials",
            ],
            rows.Select(row => row.Title?.Key)
        );
        Assert.All(rows, row => Assert.True(row.Title?.Translate));
        Assert.Equal(
            ["/favorites", "/lists", "/collection", "/specials"],
            rows.Select(row => row.MoreLink)
        );
        Assert.Equal("Weekend", Assert.IsType<NMCard>(Assert.Single(rows[1].Items).Props).Title);
    }

    // Today's /libraries/tv leaves a row with no card out.
    [Fact]
    public async Task Sections_OnATv_LeavesAnEmptyRowOut()
    {
        NMCarousel row = Assert.Single(Sent(await Overview(Screen.Tv).Sections(), Screen.Tv));

        Assert.Equal("library.base.my_lists", row.Title?.Key);
    }

    [Fact]
    public async Task HomeCard_WithATitle_IsTheHomeCardOfThatTitle()
    {
        NMHomeCard? card = await Overview(Screen.Phone).HomeCard();

        Assert.Equal("Alpha Film", card?.Title);
        Assert.Equal("/movie/11", card?.Link);
    }

    // Today's /libraries/tv has no home card.
    [Theory]
    [InlineData(Screen.Phone, true)]
    [InlineData(Screen.Tablet, true)]
    [InlineData(Screen.Desktop, true)]
    [InlineData(Screen.Tv, false)]
    [InlineData(Screen.Cast, false)]
    public void HomeCard_IsChosenByTheScreen(Screen screen, bool shown) =>
        Assert.Equal(shown, Fits(typeof(LibrariesPageController), "HomeCard", screen));

    // Today a TV asks one library as rows by letter (version=lolomo).
    [Fact]
    public async Task Letters_OnATv_IsOneRowPerLetterWithATitle()
    {
        List<NMCarousel> rows =
        [
            .. await OneLibrary(Screen.Tv).Letters(LibrariesGoldenTests.FilmsId),
        ];

        Assert.Equal(["F", "S"], rows.Select(row => row.Title?.Key));
        Assert.All(rows, row => Assert.False(row.Title?.Translate));
        Assert.Equal("Film 0001", Assert.IsType<NMCard>(Assert.Single(rows[0].Items).Props).Title);
        Assert.Equal("Show 0001", Assert.IsType<NMCard>(Assert.Single(rows[1].Items).Props).Title);
    }

    [Theory]
    [InlineData(Screen.Phone, false)]
    [InlineData(Screen.Tablet, false)]
    [InlineData(Screen.Desktop, false)]
    [InlineData(Screen.Tv, true)]
    [InlineData(Screen.Cast, true)]
    public void Letters_AreForTheScreensThatAskRowsToday(Screen screen, bool shown) =>
        Assert.Equal(shown, Fits(typeof(LibraryPageController), "Letters", screen));

    // Today's TV rows page has a hero that follows the focus; the page gives it the first card to start on.
    [Fact]
    public async Task Hero_OfTheOverviewOnATv_StartsOnTheFirstCardOfTheFirstRow()
    {
        NMHero? hero = await Overview(Screen.Tv).Hero();

        Assert.Equal("Alpha Film", hero?.Title);
        Assert.Equal("A made-up film.", hero?.Overview);
        Assert.Equal("/backdrop.jpg", hero?.Backdrop);
    }

    [Fact]
    public async Task Hero_OfOneLibraryOnATv_StartsOnItsFirstTitle()
    {
        NMHero? hero = await OneLibrary(Screen.Tv).Hero(LibrariesGoldenTests.FilmsId);

        Assert.Equal("Film 0001", hero?.Title);
        Assert.Equal("/backdrop-1001.jpg", hero?.Backdrop);
    }

    [Fact]
    public async Task Hero_OfAnEmptyLibrary_IsEmpty() =>
        Assert.Null(await OneLibrary(Screen.Tv, empty: true).Hero(LibrariesGoldenTests.FilmsId));

    [Theory]
    [InlineData(Screen.Phone, false)]
    [InlineData(Screen.Tablet, false)]
    [InlineData(Screen.Desktop, false)]
    [InlineData(Screen.Tv, true)]
    [InlineData(Screen.Cast, true)]
    public void Hero_IsForATvAndACastScreen(Screen screen, bool shown)
    {
        Assert.Equal(shown, Fits(typeof(LibrariesPageController), "Hero", screen));
        Assert.Equal(shown, Fits(typeof(LibraryPageController), "Hero", screen));
    }

    [Fact]
    public async Task NothingToShow_ALibraryWithNoTitle_SaysItIsEmpty()
    {
        NMEmptyState? state = await OneLibrary(Screen.Desktop, empty: true)
            .NothingToShow(LibrariesGoldenTests.FilmsId);

        Assert.Equal("library.empty.title", state?.Title?.Key);
        Assert.Equal("library.empty.message", state?.Message?.Key);
        Assert.Equal("library", state?.Icon);
    }

    [Fact]
    public async Task NothingToShow_AnEmptyLibraryOnAPhone_IsTodaysOneLine()
    {
        NMEmptyState? state = await OneLibrary(Screen.Phone, empty: true)
            .NothingToShow(LibrariesGoldenTests.FilmsId);

        Assert.Equal("library.base.no_titles_yet", state?.Title?.Key);
        Assert.Null(state?.Message);
        Assert.Equal("none", state?.Icon);
    }

    [Fact]
    public async Task NothingToShow_ALibraryWithTitles_IsEmpty() =>
        Assert.Null(await OneLibrary(Screen.Phone).NothingToShow(LibrariesGoldenTests.FilmsId));

    // Today a phone, a tablet and a desktop ask one library as a grid of its titles, by title.
    [Theory]
    [InlineData(Screen.Phone)]
    [InlineData(Screen.Tablet)]
    [InlineData(Screen.Desktop)]
    public async Task Grid_OnATouchOrDesktopScreen_IsTheTitlesOfTheLibraryByTitle(Screen screen)
    {
        NMGrid? grid = await OneLibrary(screen).Grid(LibrariesGoldenTests.FilmsId);

        Assert.NotNull(grid);
        Assert.Equal(
            ["Film 0001", "Show 0001"],
            grid.Items.Select(item => Assert.IsType<NMCard>(item.Props).Title)
        );
        Assert.Equal("/movie/1001", Assert.IsType<NMCard>(grid.Items[0].Props).Link);
        Assert.Equal("/tv/2001", Assert.IsType<NMCard>(grid.Items[1].Props).Link);
    }

    [Theory]
    [InlineData(Screen.Phone, true)]
    [InlineData(Screen.Tablet, true)]
    [InlineData(Screen.Desktop, true)]
    [InlineData(Screen.Tv, false)]
    [InlineData(Screen.Cast, false)]
    public void Grid_IsForTheScreensThatAskTheGridToday(Screen screen, bool shown) =>
        Assert.Equal(shown, Fits(typeof(LibraryPageController), "Grid", screen));

    [Fact]
    public async Task Grid_OfAnEmptyLibrary_IsEmpty() =>
        Assert.Null(await OneLibrary(Screen.Phone, empty: true).Grid(LibrariesGoldenTests.FilmsId));

    // One part holds the kit grid's part size; a full part names where the next one starts.
    [Fact]
    public async Task Grid_ALibraryBiggerThanOnePart_ContinuesAfterTheMark()
    {
        int partSize = NMGrid.PartSize(Screen.Desktop);
        using BudgetDatabase big = new(movies: partSize, shows: 1);
        LibraryPageController page = new(
            new LibraryQueries(big.Viewing()),
            new(Mock.Of<NoMercy.Events.IEventBus>()),
            new TwoLibraries()
        )
        {
            ControllerContext = ContextFor(Screen.Desktop),
        };

        NMGrid first = Assert.IsType<NMGrid>(await page.Grid(LibrariesGoldenTests.FilmsId));
        NMGrid? next = await page.Grid(LibrariesGoldenTests.FilmsId, ((IHasNext)first).After);

        Assert.Equal(partSize, first.Items.Count);
        Assert.Equal("Show 0001", Assert.IsType<NMCard>(Assert.Single(next!.Items).Props).Title);
        Assert.Null(((IHasNext)next).After);
    }

    // Today's letter route is a grid of the titles of one letter, by title.
    [Fact]
    public async Task Letter_IsTheGridOfTheTitlesOfThatLetter()
    {
        NMGrid? grid = await OneLetter(Screen.Phone).Grid(LibrariesGoldenTests.FilmsId, "S");

        Assert.NotNull(grid);
        Assert.Equal("Show 0001", Assert.IsType<NMCard>(Assert.Single(grid.Items).Props).Title);
    }
}
