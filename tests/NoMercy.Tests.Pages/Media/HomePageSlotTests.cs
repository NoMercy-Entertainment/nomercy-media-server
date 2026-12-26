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

using Newtonsoft.Json.Linq;
using NoMercy.Authorization;
using NoMercy.Database.Queries.Continue;
using NoMercy.Database.Queries.Genres;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Database.Queries.Overview;
using NoMercy.Database.Queries.Titles;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Extensions;
using NoMercy.NmSystem.Testing;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Changes;
using NoMercy.Pages.Media.Home;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>Each slot of the Rune home page, from the made-up home database.</summary>
[Trait("Category", "Home")]
[Collection(SeededTests.Name)]
public class HomePageSlotTests
{
    /// <summary>The home of <paramref name="user"/> (the caller by default) over <see cref="PageDatabases.Home"/>.</summary>
    internal static HomePageController PageFor(
        Screen screen,
        Guid? user = null,
        bool manager = false,
        string language = "en",
        BudgetDatabase? over = null,
        params string[] rights
    )
    {
        BudgetDatabase database = over ?? PageDatabases.Home;

        return new(
            new LibraryQueries(database.Viewing(user, language)),
            new GenreQueries(database.Viewing(user, language)),
            new ContinueQueries(database.Viewing(user, language)),
            new TitleQueries(database.Viewing(user, language))
        )
        {
            ControllerContext = PageDatabases.ContextFor(screen, language, user, manager, rights),
        };
    }

    [Fact]
    public async Task NothingToShow_NoLibraries_SaysSoToAnyone()
    {
        NMEmptyState? state = await PageFor(Screen.Phone, PageDatabases.NoLibraries)
            .NothingToShow();

        Assert.Equal("home.empty.no_libraries", state?.Title?.Key);
        Assert.Equal("home.empty.ask_owner", state?.Message?.Key);
        Assert.Equal("library", state?.Icon);
        Assert.Null(state?.Actions);
    }

    [Fact]
    public async Task NothingToShow_NoLibrariesForAManager_OffersToCreateOne()
    {
        NMEmptyState? state = await PageFor(Screen.Phone, PageDatabases.NoLibraries, manager: true)
            .NothingToShow();

        Assert.Equal("home.empty.create_first_library", state?.Message?.Key);
        Assert.Equal("library", state?.Icon);
        Assert.Equal(("home.empty.add_library", "/dashboard/libraries"), OnlyButton(state));
    }

    [Fact]
    public async Task NothingToShow_MusicLibrariesOnly_OffersToOpenMusic()
    {
        NMEmptyState? state = await PageFor(Screen.Phone, PageDatabases.MusicOnly).NothingToShow();

        Assert.Equal("home.empty.music_only", state?.Title?.Key);
        Assert.Equal("library", state?.Icon);
        Assert.Equal(("home.empty.open_music", "/music/start"), OnlyButton(state));
    }

    // The one main button of an empty home, and the page it opens.
    private static (string? Title, string? Target) OnlyButton(NMEmptyState? state)
    {
        UiAction button = Assert.Single(state?.Actions ?? []);

        Assert.Equal("navigate", button.Action.Kind);
        Assert.True(button.IsPrimary);

        return (button.Title?.Key, button.Action.Target);
    }

    [Fact]
    public async Task NothingToShow_ScanningLibrary_SaysItIsScanning()
    {
        NMEmptyState? state = await PageFor(Screen.Phone, PageDatabases.Scanning).NothingToShow();

        Assert.Equal("library.scanning.title", state?.Title?.Key);
        Assert.Equal("scanning", state?.Icon);
        Assert.Null(state?.Actions);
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

    // Today's desktop home card has toggle seen and like between play and info; the page declares them.
    [Fact]
    public async Task HomeCard_OnADesktop_DeclaresSeenAndLike()
    {
        NMHomeCard? card = await PageFor(Screen.Desktop, rights: MediaPermissionKeys.HistoryWrite)
            .HomeCard();

        Assert.Equal(["seen", "like"], card?.Actions?.Select(action => action.Id));

        UiAction seen = card!.Actions![0];
        Assert.Equal(
            ("check", "home.toggle_seen", false, null),
            (seen.Icon, seen.Title?.Key, seen.IsOn, seen.IsDisabled)
        );
        Assert.Equal(("POST", "/userData/seen"), (seen.Action.Method, seen.Action.Target));
        Assert.Equal(("DELETE", "/userData/seen"), (seen.Undo?.Method, seen.Undo?.Target));

        UiAction like = card.Actions[1];
        Assert.Equal(
            ("heart", "components.buttons.favorite", false, null),
            (like.Icon, like.Title?.Key, like.IsOn, like.IsDisabled)
        );
        Assert.Equal(
            ("request", "POST", "/movie/11/like"),
            (like.Action.Kind, like.Action.Method, like.Action.Target)
        );
        Assert.Equal(
            ("request", "POST", "/movie/11/like"),
            (like.Undo?.Kind, like.Undo?.Method, like.Undo?.Target)
        );
        Assert.True(JObject.FromObject(like.Action.Body!)["value"]?.Value<bool>());
        Assert.False(JObject.FromObject(like.Undo!.Body!)["value"]?.Value<bool>());
    }

    [Fact]
    public async Task HomeCard_OnADesktop_ALikedTitleHasItsLikeOnWithAFilledHeart()
    {
        NMHomeCard? card = await PageFor(Screen.Desktop, PageDatabases.Liker).HomeCard();

        UiAction? like = card?.Actions?.Single(action => action.Id == "like");
        Assert.Equal((true, "heartFilled"), (like?.IsOn, like?.Icon));
    }

    [Fact]
    public async Task HomeCard_OnADesktop_AWatchedTitleHasItsSeenOn()
    {
        NMHomeCard? card = await PageFor(
                Screen.Desktop,
                PageDatabases.Liker,
                rights: MediaPermissionKeys.HistoryWrite
            )
            .HomeCard();

        Assert.True(card?.Actions?.Single(action => action.Id == "seen").IsOn);
    }

    [Fact]
    public async Task HomeCard_ForAViewerWhoMayNotWriteTheHistory_HasNoSeen()
    {
        NMHomeCard? card = await PageFor(Screen.Desktop).HomeCard();

        Assert.Equal(["like"], card?.Actions?.Select(action => action.Id));
    }

    // The phone and tablet homes have no such buttons today.
    [Theory]
    [InlineData(Screen.Phone)]
    [InlineData(Screen.Tablet)]
    public async Task HomeCard_OnAPhoneOrTablet_DeclaresNoAction(Screen screen) =>
        Assert.Null((await PageFor(screen, PageDatabases.Liker).HomeCard())?.Actions);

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
            ClientInfo client = new(
                new(Guid.NewGuid().ToString(), new HashSet<string>()),
                new(screen, Input.Touch, new HashSet<string>()),
                "en",
                "US"
            );

            Assert.Equal(name == slotName, fits.Fits(client));
        }
    }

    [Fact]
    public async Task ContinueWatching_ForANewUser_IsAnEmptyRow()
    {
        NMCarousel row = await PageFor(Screen.Phone).ContinueWatching();

        Assert.Equal("home.continue_watching", row.Title?.Key);
        Assert.True(row.Title?.Translate);
        Assert.Empty(row.Items);
    }

    [Fact]
    public async Task ContinueWatching_WithAPlay_GivesTheCardAMenuToRemoveIt()
    {
        NMCarousel row = await PageFor(Screen.Phone, PageDatabases.Liker).ContinueWatching();

        NMCard card = Assert.IsType<NMCard>(Assert.Single(row.Items).Props);
        UiAction remove = Assert.Single(card.Menu!);
        Assert.Equal("remove-continue", remove.Id);
        Assert.Equal(TitleActions.RemoveContinueTitle, remove.Title?.Key);
        Assert.True(remove.IsDestructive);
        Assert.Equal("request", remove.Action.Kind);
        Assert.Equal("DELETE", remove.Action.Method);
        Assert.Equal("/userData/continue", remove.Action.Target);
        Assert.Equal(
            JObject.FromObject(new { id = "11", type = "movie" }).ToString(),
            JObject.FromObject(remove.Action.Body!).ToString()
        );
        Assert.Equal(TitleActions.RemoveContinueConfirm, remove.Action.Confirm?.Key);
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

    // Today's home shuffles a genre's films in id order, so one test seed gives the old and the new home one row order.
    [Fact]
    public async Task Genres_WithTheTestSeed_ShufflesTheFilmsFromTheirIdOrder()
    {
        RandomSeed.Value = 7;
        try
        {
            HomePageController page = PageFor(Screen.Phone, over: PageDatabases.GenreOrder);
            NMCarousel row = Assert.Single(await page.Genres());

            Assert.Equal(
                PageDatabases.ActionFilms.Order().Randomize().Select(id => $"/movie/{id}"),
                row.Items.Select(item => Assert.IsType<NMCard>(item.Props).Link)
            );
        }
        finally
        {
            RandomSeed.Value = null;
        }
    }

    // The libraries page card: today's route and the new page read other rows, and one seed must still pick one title.
    [Theory]
    [InlineData(7)]
    [InlineData(1234)]
    public async Task RandomCard_WithTheTestSeed_IsTheSameShowAndFilmOnTheOldRouteAndTheNewPage(
        int seed
    )
    {
        RandomSeed.Value = seed;
        try
        {
            using BudgetDatabase database = new(movies: 9, shows: 7);
            LibraryRepository today = new(database);
            HomeTvCardDto? show = await today.GetRandomTvCardAsync(Me, "en", "US");
            HomeMovieCardDto? film = await today.GetRandomMovieCardAsync(Me, "en", "US");

            List<TitleCardRow> picks = await new OverviewQueries(database.Viewing()).RandomTitles(
                "en",
                pick: null,
                CancellationToken.None
            );

            Assert.Equal(
                [
                    (MediaTypes.TvMediaType, show!.Id),
                    (MediaTypes.MovieMediaType, film!.Id),
                ],
                picks.Select(pick => (pick.Kind, pick.Id))
            );
        }
        finally
        {
            RandomSeed.Value = null;
        }
    }

    private static readonly Guid Me = BudgetDatabase.Caller;

    [Fact]
    public void GenreTitles_InAnyOrder_ComeOutAsMoviesByIdThenShowsById()
    {
        GenreTitle[] titles =
        [
            Title(MediaTypes.TvMediaType, 9),
            Title(MediaTypes.MovieMediaType, 31),
            Title(MediaTypes.TvMediaType, 4),
            Title(MediaTypes.MovieMediaType, 12),
        ];

        Assert.Equal(
            [
                (MediaTypes.MovieMediaType, 12),
                (MediaTypes.MovieMediaType, 31),
                (MediaTypes.TvMediaType, 4),
                (MediaTypes.TvMediaType, 9),
            ],
            titles.MoviesThenShowsById().Select(title => (title.Kind, title.TitleId))
        );
    }

    private static GenreTitle Title(string kind, int id) =>
        new()
        {
            GenreId = 28,
            Kind = kind,
            TitleId = id,
        };

    // Today's web home writes "See all" next to a row title; the page sends the words as a key the app translates.
    [Fact]
    public async Task Genres_WithATitle_ItsRowCarriesTheSeeAllWordsAsAKey()
    {
        NMCarousel? row = PageDatabases.AsSent(
            Assert.Single(await PageFor(Screen.Desktop).Genres()),
            Screen.Desktop
        );

        Assert.Equal("components.carousel.see_all", row?.MoreLinkText?.Key);
        Assert.True(row?.MoreLinkText?.Translate);
    }

    // Today's TV and cast homes end a row with a "Show All" card.
    [Theory]
    [InlineData(Screen.Tv)]
    [InlineData(Screen.Cast)]
    public async Task Genres_OnATvScreen_ItsRowCarriesTheShowAllWords(Screen screen)
    {
        NMCarousel? row = PageDatabases.AsSent(
            Assert.Single(await PageFor(screen).Genres()),
            screen
        );

        Assert.Equal("components.carousel.show_all", row?.MoreLinkText?.Key);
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
        Assert.Equal("library.base.latest_in", row.Title?.Key);
        Assert.Equal("Films", JObject.FromObject(row.Title!.Values!)["library"]?.Value<string>());
        Assert.Single(row.Items);
    }

    // Today's library rows hold as many cards as the genre rows below them.
    [Fact]
    public async Task LatestInLibraries_OnADesktop_FillsTheRowToTheCarouselLimit()
    {
        using BudgetDatabase database = new(movies: 40, shows: 0);

        IEnumerable<NMCarousel> rows = await PageFor(Screen.Desktop, over: database)
            .LatestInLibraries();

        Assert.Equal(UiLimits.MaximumCardsInCarousel, Assert.Single(rows).Items.Count);
    }

    // Every load picks another title, so a press on the card's own heart must not reload the card.
    [Fact]
    public void HomeCard_KeepsItsTitleWhenAVideoLikeChanges() =>
        Assert.Empty(
            typeof(HomePageController)
                .GetMethod(nameof(HomePageController.HomeCard))!
                .GetCustomAttributes(typeof(UpdateOnAttribute<VideoLike>), inherit: false)
        );
}
