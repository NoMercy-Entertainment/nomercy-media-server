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
using I18N.DotNet;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using NoMercy.Api.Components;
using NoMercy.Api.Controllers.V1.Media;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Extensions;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Api.Media;

/// <summary>Each slot of the two Rune library pages, from the same data as today's /libraries routes.</summary>
[Trait("Category", "Libraries")]
public class LibrariesPageSlotTests
{
    private const string Films = "01JZ0000000000000000000001";

    internal static Microsoft.AspNetCore.Mvc.ControllerContext ContextFor(
        Screen screen,
        string language = "en"
    )
    {
        ClientInfo client = LibrariesGoldenTests.Client(screen, language);

        ServiceCollection services = new();
        services.AddSingleton(client);

        return new()
        {
            HttpContext = new DefaultHttpContext
            {
                RequestServices = services.BuildServiceProvider(),
            },
        };
    }

    private static LibrariesPageController Overview(Screen screen, int titlesInFilms = 2)
    {
        LibrariesGoldenTests.Fakes fakes = LibrariesGoldenTests.FakeData();
        fakes
            .Libraries.Setup(r =>
                r.GetLibraryItemCountsAsync(
                    LibrariesGoldenTests.Caller,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                new Dictionary<Ulid, int> { [LibrariesGoldenTests.FilmsId] = titlesInFilms }
            );

        return new(
            LibrariesGoldenTests.ServiceWith(fakes, LibrariesGoldenTests.Client(screen)),
            LibrariesPageAnimeTests.NoAnime()
        )
        {
            ControllerContext = ContextFor(screen),
        };
    }

    private static LibraryPageController OneLibrary(Screen screen, bool empty = false) =>
        new(
            LibrariesGoldenTests.ServiceWith(
                LibrariesGoldenTests.FakeData(empty),
                LibrariesGoldenTests.Client(screen)
            ),
            new(Mock.Of<NoMercy.Events.IEventBus>())
        )
        {
            ControllerContext = ContextFor(screen),
        };

    // The rows of a slot as the engine sends them to a screen: each fitted by the kit, the left-out ones gone.
    private static List<NMCarousel> Sent(IEnumerable<NMCarousel> rows, Screen screen) =>
        [.. rows.Select(row => LibrariesGoldenTests.AsSent(row, screen)).OfType<NMCarousel>()];

    private static bool Fits(Type page, string slot, Screen screen) =>
        page.GetMethod(slot)!
            .GetCustomAttribute<ShowForAttribute>()!
            .Fits(
                new(
                    new(Guid.NewGuid(), new HashSet<Permission>()),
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
        NMCarousel row = Assert.Single(Sent(await Overview(screen).Libraries(), screen));

        Assert.Equal("Films", row.Title?.Key);
        Assert.False(row.Title?.Translate);
        Assert.Equal($"/libraries/{Films}", row.MoreLink);
        Assert.Equal("See all", row.MoreLinkText?.Key);
        Assert.True(row.MoreLinkText?.Translate);
        Assert.Equal(
            ["Alpha Film", "Beta Show"],
            row.Items.Select(item => Assert.IsType<NMCard>(item.Props).Title)
        );
    }

    // Today's /libraries/mobile sends a library of more than 500 titles to its letter page.
    [Fact]
    public async Task Libraries_OnAPhone_ABigLibraryLinksToItsLetterPage()
    {
        NMCarousel row = Assert.Single(
            await Overview(Screen.Phone, titlesInFilms: 501).Libraries()
        );

        Assert.Equal($"/libraries/{Films}/letter/A", row.MoreLink);
    }

    // Today's /libraries/tv has every library and ends a row with a "Show All" card.
    [Theory]
    [InlineData(Screen.Tv)]
    [InlineData(Screen.Cast)]
    public async Task Libraries_OnATvScreen_HasEveryLibrary(Screen screen)
    {
        List<NMCarousel> rows = Sent(
            await Overview(screen, titlesInFilms: 501).Libraries(),
            screen
        );

        Assert.Equal(["Films", "Songs"], rows.Select(row => row.Title?.Key));
        Assert.Equal($"/libraries/{Films}", rows[0].MoreLink);
        Assert.Equal("Show All", rows[0].MoreLinkText?.Key);
    }

    [Fact]
    public async Task Sections_OnAPhone_AreTheFourRowsOfTodayInOrder()
    {
        List<NMCarousel> rows = [.. await Overview(Screen.Phone).Sections()];

        Assert.Equal(
            ["Favorites", "My Lists", "Collections", "Specials"],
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

        Assert.Equal("My Lists", row.Title?.Key);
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

        Assert.Equal(["A", "B"], rows.Select(row => row.Title?.Key));
        Assert.All(rows, row => Assert.False(row.Title?.Translate));
        Assert.Equal("Alpha Film", Assert.IsType<NMCard>(Assert.Single(rows[0].Items).Props).Title);
        Assert.Equal("Beta Show", Assert.IsType<NMCard>(Assert.Single(rows[1].Items).Props).Title);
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

        Assert.Equal("Alpha Film", hero?.Title);
        Assert.Equal("/backdrop.jpg", hero?.Backdrop);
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
        NMEmptyState? state = await OneLibrary(Screen.Phone, empty: true)
            .NothingToShow(LibrariesGoldenTests.FilmsId);

        Assert.Equal("This library is empty", state?.Title?.Key);
        Assert.Equal(
            "Add media to the library folders and it will appear here.",
            state?.Message?.Key
        );
        Assert.Equal("library", state?.Icon);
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
            ["Alpha Film", "Beta Show"],
            grid.Items.Select(item => Assert.IsType<NMCard>(item.Props).Title)
        );
        Assert.Equal("/movie/11", Assert.IsType<NMCard>(grid.Items[0].Props).Link);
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

    // The first part is today's first page: 300 movies and 300 shows from the start.
    [Fact]
    public async Task Grid_TheFirstPart_AsksTodaysFirstPage()
    {
        LibrariesGoldenTests.Fakes fakes = LibrariesGoldenTests.FakeData();
        LibraryPageController page = new(
            LibrariesGoldenTests.ServiceWith(fakes),
            new(Mock.Of<NoMercy.Events.IEventBus>())
        )
        {
            ControllerContext = ContextFor(Screen.Desktop),
        };

        await page.Grid(LibrariesGoldenTests.FilmsId);

        fakes.Libraries.Verify(r =>
            r.GetLibraryMovieCardsByTitleAsync(
                LibrariesGoldenTests.Caller,
                LibrariesGoldenTests.FilmsId,
                "US",
                300,
                0,
                It.IsAny<CancellationToken>()
            )
        );
    }

    // The next part starts where the client says the last one ended, as page 1 of today's route does.
    [Fact]
    public async Task Grid_AfterAPart_AsksTheTitlesFromThere()
    {
        LibrariesGoldenTests.Fakes fakes = LibrariesGoldenTests.FakeData();
        LibraryPageController page = new(
            LibrariesGoldenTests.ServiceWith(fakes),
            new(Mock.Of<NoMercy.Events.IEventBus>())
        )
        {
            ControllerContext = ContextFor(Screen.Desktop),
        };

        await page.Grid(LibrariesGoldenTests.FilmsId, "300");

        fakes.Libraries.Verify(r =>
            r.GetLibraryTvCardsByTitleAsync(
                LibrariesGoldenTests.Caller,
                LibrariesGoldenTests.FilmsId,
                "US",
                300,
                300,
                It.IsAny<CancellationToken>()
            )
        );
    }

    // A part that is full on either list has more after it; a part that is not full is the last.
    [Theory]
    [InlineData(0, 300, 12, "300")]
    [InlineData(0, 12, 300, "300")]
    [InlineData(300, 300, 300, "600")]
    [InlineData(0, 299, 299, null)]
    [InlineData(600, 0, 0, null)]
    public void Grid_NamesWhatComesAfterAFullPart(int skip, int movies, int shows, string? after) =>
        Assert.Equal(after, LibraryPageController.AfterOf(skip, 300, movies, shows));

    [Theory]
    [InlineData(null, 0)]
    [InlineData("300", 300)]
    [InlineData("-5", 0)]
    [InlineData("many", 0)]
    public void Grid_ReadsWhereAPartStarts(string? after, int skip) =>
        Assert.Equal(skip, LibraryPageController.SkipOf(after));

    // Today's letter route is a grid of the titles of one letter, by title.
    [Fact]
    public async Task Letter_IsTheGridOfTheTitlesOfThatLetter()
    {
        LibrariesGoldenTests.Fakes fakes = LibrariesGoldenTests.FakeData();
        fakes
            .Libraries.Setup(r =>
                r.GetPaginatedLibraryMovieCardsAsync(
                    LibrariesGoldenTests.Caller,
                    LibrariesGoldenTests.FilmsId,
                    "B",
                    "en",
                    "US",
                    300,
                    0,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([
                new()
                {
                    Id = 12,
                    Title = "Bravo Film",
                    TitleSort = "bravo film",
                },
            ]);
        fakes
            .Libraries.Setup(r =>
                r.GetPaginatedLibraryTvCardsAsync(
                    LibrariesGoldenTests.Caller,
                    LibrariesGoldenTests.FilmsId,
                    "B",
                    "en",
                    "US",
                    300,
                    0,
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync([
                new()
                {
                    Id = 21,
                    Title = "Beta Show",
                    TitleSort = "beta show",
                },
            ]);
        LibraryLetterPageController page = new(LibrariesGoldenTests.ServiceWith(fakes))
        {
            ControllerContext = ContextFor(Screen.Phone),
        };

        NMGrid? grid = await page.Grid(LibrariesGoldenTests.FilmsId, "B");

        Assert.NotNull(grid);
        Assert.Equal(
            ["Beta Show", "Bravo Film"],
            grid.Items.Select(item => Assert.IsType<NMCard>(item.Props).Title)
        );
    }

    [Fact]
    public void Dutch_AnswersEveryWordOfBothPagesInDutch()
    {
        Localizer localizer = new();
        localizer.LoadXML(typeof(LibrariesPageController).Assembly, "Resources.I18N.xml", "nl");
        LocalizationHelper.UseForCurrentRequest(localizer);

        LibrariesPageController overview = Overview(Screen.Phone);
        overview.ControllerContext = ContextFor(Screen.Phone, "nl");
        LibraryPageController library = OneLibrary(Screen.Phone);
        library.ControllerContext = ContextFor(Screen.Phone, "nl");

        Translations first = overview.Translations();
        Translations second = library.Translations();

        Assert.Equal("Mijn lijsten", first.Texts["My Lists"]);
        Assert.Equal("Deze bibliotheek is leeg", second.Texts["This library is empty"]);
        Assert.Equal(14, LibrariesPageController.Words.Length);
        Assert.Equal(4, LibraryPageController.Words.Length);
        // "Specials" and "Winter {year}" are the same in Dutch, and a word equal to its key is not sent.
        foreach (string key in LibrariesPageController.Words.Except(["Specials", "Winter {year}"]))
            Assert.True(first.Texts.ContainsKey(key), $"no Dutch text for \"{key}\"");
        foreach (string key in LibraryPageController.Words)
            Assert.True(second.Texts.ContainsKey(key), $"no Dutch text for \"{key}\"");
    }
}
