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
using Newtonsoft.Json.Linq;
using NoMercy.Authorization;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Queries.TvShows;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Configuration;
using NoMercy.NmSystem.Domain;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Info;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>The info hero shows every row of the current info page, in its order.</summary>
[Trait("Category", "MediaPages")]
public class InfoHeroBaselineTests
{
    private static readonly BudgetDatabase Source = InfoBaselineCatalog.Catalog;

    private const string MovieKind = MediaTypes.MovieMediaType;
    private const string TvKind = MediaTypes.TvMediaType;

    // The watch list and the lists of the viewer stand before the items of a manager.
    private const int ListItems = 2;

    private static readonly string[] ManagerRights =
    [
        MediaPermissionKeys.MoviesManage,
        MediaPermissionKeys.TvManage,
    ];

    private static InfoPageController InfoPage(Guid? user = null, params string[] rights) =>
        InfoPages.On(Source, Screen.Desktop, user, rights);

    private static async Task<NMInfoHero> Hero(
        int id,
        string kind = MovieKind,
        Guid? user = null,
        params string[] rights
    ) => (await InfoPage(user, rights).InfoHero(kind, id.ToString()))!;

    private static UiAction Control(NMInfoHero hero, string id) =>
        hero.Actions!.Single(action => action.Id == id);

    private static ActionData ListsOf(NMInfoHero hero) =>
        Control(hero, "manage").Action.Items!.Single(item => item.Id == "add-to-list").Action;

    private static List<NMTags> TagLists(NMInfoHero hero) =>
        [.. hero.Info.Select(item => item.Props).OfType<NMTags>()];

    private static NMTags TagList(NMInfoHero hero, string header) =>
        TagLists(hero).Single(tags => tags.Header!.Key == header);

    private static List<NMCard> Pictures(NMCarousel? row) =>
        [.. row?.Items.Select(item => Assert.IsType<NMCard>(item.Props)) ?? []];

    [Fact]
    public async Task InfoHero_ForAViewer_KeepsTheRowShortAndPutsTheListsInTheMenu()
    {
        NMInfoHero hero = await Hero(InfoBaselineCatalog.FullFilmId);
        UiAction menu = Control(hero, "manage");

        Assert.Equal(
            ["play", "trailer", "share", "like", "manage"],
            hero.Actions!.Select(action => action.Id)
        );
        Assert.Equal("components.cards.more_options", menu.Title!.Key);
        Assert.Equal(["watch-list", "add-to-list"], menu.Action.Items!.Select(item => item.Id));
    }

    [Fact]
    public async Task InfoHero_ForAViewerWhoCanOnlyManageLibraries_HasNoManagerItems()
    {
        NMInfoHero hero = await Hero(
            InfoBaselineCatalog.FullFilmId,
            rights: MediaPermissionKeys.LibraryManage
        );

        Assert.Equal(
            ["watch-list", "add-to-list"],
            Control(hero, "manage").Action.Items!.Select(item => item.Id)
        );
    }

    [Theory]
    [InlineData(false, "components.buttons.add_to_watchlist", "bookmarkAdd", true)]
    [InlineData(true, "components.buttons.remove_from_watchlist", "bookmark", false)]
    public void WatchListItem_NamesWhatAPressDoes(
        bool isOnList,
        string title,
        string icon,
        bool adds
    )
    {
        UiAction item = TitleActions.WatchListItem(new("/movie/9", UriKind.Relative), isOnList);

        Assert.Equal((title, icon), (item.Title!.Key, item.Icon));
        Assert.Null(item.IsOn);
        Assert.Equal("/movie/9/watch-list", item.Action.Target);
        Assert.Equal(new Dictionary<string, bool> { ["add"] = adds }, item.Action.Body);
    }

    [Fact]
    public async Task InfoHero_OfAMovieWithoutAFile_CountsItsStoredMinutesAsMinutes()
    {
        NMInfoHero hero = await Hero(InfoBaselineCatalog.OfflineFilmId);

        Assert.Equal(
            InfoBaselineCatalog.OfflineMinutes * 60,
            Assert.IsType<NMFacts>(hero.Info[0].Props).Duration
        );
    }

    [Fact]
    public void AddToLibrary_WithMoreThanOneLibrary_IsAListOfThem()
    {
        LibraryMenuRow films = new(BudgetDatabase.FilmsId, "Films", MovieKind, 0);
        LibraryMenuRow classics = new(BudgetDatabase.DecoyId, "Classics", MovieKind, 1);

        UiAction? add = TitleRecordActions.AddToLibrary(
            new("/movie/9", UriKind.Relative),
            [films, classics],
            MovieKind
        );

        Assert.Equal(("add-to-library", "menu"), (add?.Id, add?.Action.Kind));
        Assert.Equal(TitleRecordActions.AddMovieTitle, add?.Title?.Key);
        Assert.Equal(
            [
                ("Films", $"/movie/9/add?libraryId={films.Id}"),
                ("Classics", $"/movie/9/add?libraryId={classics.Id}"),
            ],
            add?.Action.Items?.Select(item => (item.Title?.Key, item.Action.Target))
        );
    }

    [Theory]
    [InlineData(Screen.Phone)]
    [InlineData(Screen.Tablet)]
    public async Task InfoHero_OfAManagerOffTheDesktop_HasNoMenu(Screen screen)
    {
        InfoPageController page = InfoPages.On(Source, screen, user: null, ManagerRights);

        NMInfoHero? hero = await page.InfoHero(TvKind, $"{InfoBaselineCatalog.ShowId}");

        Assert.DoesNotContain(Assert.IsType<NMInfoHero>(hero).Actions!, action =>
            action.Id == "manage"
        );
    }

    [Fact]
    public async Task InfoHero_ManagerItems_AreReloadAddDeleteAndTheTmdbEdit()
    {
        NMInfoHero hero = await Hero(InfoBaselineCatalog.FullFilmId, rights: ManagerRights);

        ActionData menu = Control(hero, "manage").Action;
        List<UiAction> items = [.. menu.Items!.Skip(ListItems)];

        Assert.Equal("menu", menu.Kind);
        Assert.Equal(
            ["rescan", "refresh", "add-to-library", "delete", "edit"],
            items.Select(item => item.Id)
        );
        Assert.Equal(
            [
                "library.base.rescan_files",
                "library.base.refresh_metadata",
                TitleRecordActions.AddMovieTitle,
                TitleRecordActions.DeleteMovieTitle,
                "library.base.edit_on_tmdb",
            ],
            items.Select(item => item.Title!.Key)
        );
        Assert.Equal(
            [
                "arrowRefreshHorizontal",
                "arrowRefreshHorizontal",
                "folderAdd",
                "folderRemove",
                "edit",
            ],
            items.Select(item => item.Icon)
        );
        Assert.Equal(
            [
                ("POST", "/movie/601/rescan"),
                ("POST", "/movie/601/refresh"),
                ("POST", $"/movie/601/add?libraryId={BudgetDatabase.FilmsId}"),
                ("DELETE", "/movie/601"),
                (null, "https://www.themoviedb.org/movie/601/edit"),
            ],
            items.Select(item => (item.Action.Method, item.Action.Target))
        );
    }

    [Fact]
    public async Task InfoHero_ManagerMenu_AsksBeforeItDeletes()
    {
        NMInfoHero hero = await Hero(InfoBaselineCatalog.FullFilmId, rights: ManagerRights);

        UiAction delete = Control(hero, "manage").Action.Items!.Single(item => item.Id == "delete");

        Assert.True(delete.IsDestructive);
        Assert.NotNull(delete.Action.Confirm);
    }

    [Fact]
    public async Task InfoHero_ManagerMenuOfAShow_UsesTheShowRoutes()
    {
        NMInfoHero hero = await Hero(InfoBaselineCatalog.ShowId, TvKind, rights: ManagerRights);

        Assert.Equal(
            [
                "/tv/2001/rescan",
                "/tv/2001/refresh",
                "/tv/2001",
                "/tv/2001/missing",
                "https://www.themoviedb.org/tv/2001/edit",
            ],
            Control(hero, "manage").Action.Items!.Skip(ListItems).Select(item => item.Action.Target)
        );
    }

    [Fact]
    public async Task InfoHero_Play_NavigatesToTheWatchLink()
    {
        NMInfoHero hero = await Hero(InfoBaselineCatalog.FullFilmId);

        UiAction play = Control(hero, "play");

        Assert.Equal(("navigate", "/movie/601/watch"), (play.Action.Kind, play.Action.Target));
        Assert.True(play.IsPrimary);
        Assert.NotEqual(true, play.IsDisabled);
        Assert.Equal("components.cards.watch", play.Title!.Key);
    }

    [Fact]
    public async Task InfoHero_Play_OfAStartedMovieReadsResumeWithNothingMore()
    {
        NMInfoHero hero = await Hero(InfoBaselineCatalog.StartedFilmId);

        UiAction play = Control(hero, "play");

        Assert.Equal("components.buttons.resume", play.Title!.Key);
        Assert.Null(play.Title.Values);
        Assert.Equal("/movie/604/watch", play.Action.Target);
    }

    [Fact]
    public async Task InfoHero_Play_OfAFinishedMovieFallsBackToWatch()
    {
        NMInfoHero hero = await Hero(InfoBaselineCatalog.FinishedFilmId);

        Assert.Equal("components.cards.watch", Control(hero, "play").Title!.Key);
    }

    [Fact]
    public void Play_ResumingAnEpisodeWithoutALength_ReadsResumeAndPointsAtTheEpisode()
    {
        ContinueTarget target = new(
            ContinueTarget.Resume,
            1,
            2,
            "Pilot",
            0.2,
            null,
            new("/tv/9/watch?season=1&episode=2", UriKind.Relative)
        );

        UiAction play = TitleActions.Play(new("/tv/9", UriKind.Relative), true, target);

        Assert.Equal("components.buttons.resume", play.Title!.Key);
        Assert.Equal("/tv/9/watch?season=1&episode=2", play.Action.Target);
    }

    [Fact]
    public void Play_WithTheNextEpisode_ReadsWatchAndPointsAtThatEpisode()
    {
        ContinueTarget target = new(
            ContinueTarget.Next,
            1,
            3,
            "Third",
            0,
            null,
            new("/tv/9/watch?season=1&episode=3", UriKind.Relative)
        );

        UiAction play = TitleActions.Play(new("/tv/9", UriKind.Relative), true, target);

        Assert.Equal("components.cards.watch", play.Title!.Key);
        Assert.Equal("/tv/9/watch?season=1&episode=3", play.Action.Target);
    }

    [Fact]
    public async Task InfoHero_Play_OfAShowThatWasNotStartedKeepsTheWatchWords()
    {
        NMInfoHero hero = await Hero(InfoBaselineCatalog.ShowId, TvKind);

        Assert.Equal("components.cards.watch", Control(hero, "play").Title!.Key);
    }

    [Fact]
    public async Task InfoHero_ForAMovieWithoutAFileOrAService_DisablesPlayAsNotAvailable()
    {
        NMInfoHero hero = await Hero(InfoBaselineCatalog.UnofferedFilmId);

        UiAction play = Control(hero, "play");

        Assert.True(play.IsDisabled);
        Assert.Equal("library.base.not_available", play.Title!.Key);
        Assert.Equal("playUnavailable", play.Icon);
    }

    [Fact]
    public async Task InfoHero_Trailer_AsksTheCatalogFirstAndThenTheYoutubeVideos()
    {
        NMInfoHero hero = await Hero(InfoBaselineCatalog.FullFilmId);

        ActionData trailer = Control(hero, "trailer").Action;

        Assert.Equal("play", trailer.Kind);
        Assert.Equal(
            [new MediaSource("tmdb", "movie/601"), new MediaSource("youtube", "yt601")],
            trailer.Sources
        );
    }

    [Fact]
    public async Task InfoHero_Trailer_OfATitleWithoutVideosAsksTheCatalog()
    {
        NMInfoHero hero = await Hero(InfoBaselineCatalog.OfflineFilmId);

        Assert.Equal(
            [new MediaSource("tmdb", "movie/602")],
            Control(hero, "trailer").Action.Sources
        );
    }

    [Fact]
    public void Trailer_PutsTheVideosNamedATrailerBeforeTheOthers()
    {
        UiAction trailer = TitleActions.Trailer(
            TvKind,
            9,
            [
                new("teaser", "Trailer", "First look", "YouTube"),
                new("elsewhere", "Trailer", "Main Trailer", "Vimeo"),
                new("main", "Trailer", "Main Trailer", "YouTube"),
            ]
        );

        Assert.Equal(
            ["tv/9", "main", "teaser"],
            trailer.Action.Sources!.Select(source => source.Key)
        );
    }

    [Fact]
    public async Task InfoHero_Share_SharesTheAbsoluteAddressOfTheTitle()
    {
        NMInfoHero hero = await Hero(InfoBaselineCatalog.FullFilmId);

        ActionData share = Control(hero, "share").Action;

        Assert.Equal("share", share.Kind);
        Assert.Equal(
            $"{ExternalServicesConfig.Current.AppBaseUrl.TrimEnd('/')}/movie/601",
            share.Target
        );
    }

    [Fact]
    public async Task InfoHero_AddToList_OffersEachListOfTheViewerAsARequest()
    {
        NMInfoHero hero = await Hero(InfoBaselineCatalog.FullFilmId);

        ActionData menu = ListsOf(hero);
        List<UiAction> items = [.. menu.Items!];

        Assert.Equal("menu", menu.Kind);
        Assert.Equal(["Friday", "Weekend"], items.Select(item => item.Title!.Key));
        Assert.All(items, item => Assert.False(item.Title!.Translate));
        Assert.Equal(
            [
                ("POST", $"/playlists/{InfoBaselineCatalog.FridayId}/items"),
                ("POST", $"/playlists/{InfoBaselineCatalog.WeekendId}/items"),
            ],
            items.Select(item => (item.Action.Method, item.Action.Target))
        );
        Assert.Equal(
            new Dictionary<string, string> { ["kind"] = "movie", ["media_id"] = "601" },
            items[0].Action.Body
        );
    }

    [Fact]
    public async Task InfoHero_ForAViewerWithoutLists_OffersOneDisabledNoListsYetItem()
    {
        NMInfoHero hero = await Hero(
            InfoBaselineCatalog.FullFilmId,
            user: InfoBaselineCatalog.Bare
        );

        ActionData menu = ListsOf(hero);
        UiAction item = Assert.Single(menu.Items!);

        Assert.Equal("menu", menu.Kind);
        Assert.Equal("library.base.no_lists_yet", item.Title!.Key);
        Assert.True(item.Title.Translate);
        Assert.True(item.IsDisabled);
        Assert.Equal("none", item.Action!.Kind);
    }

    [Fact]
    public async Task InfoHero_ForAShow_FactsHoldTheEpisodeCount()
    {
        NMInfoHero hero = await Hero(InfoBaselineCatalog.ShowId, TvKind);

        Assert.Equal(
            InfoBaselineCatalog.Episodes,
            Assert.IsType<NMFacts>(hero.Info[0].Props).EpisodeCount
        );
    }

    [Fact]
    public async Task InfoHero_ForAMovie_FactsHoldNoEpisodeCount()
    {
        NMInfoHero hero = await Hero(InfoBaselineCatalog.FullFilmId);

        Assert.Null(Assert.IsType<NMFacts>(hero.Info[0].Props).EpisodeCount);
    }

    [Fact]
    public async Task InfoHero_ForAShow_FactsHoldTheEpisodesWithAFileOutOfAllEpisodes()
    {
        NMInfoHero hero = await Hero(InfoBaselineCatalog.ShowId, TvKind);
        NMFacts facts = Assert.IsType<NMFacts>(hero.Info[0].Props);

        Assert.Equal(1, facts.Have);
        Assert.Equal(InfoBaselineCatalog.Episodes, facts.Total);
    }

    [Fact]
    public async Task InfoHero_ForAMovie_FactsHoldNoHaveAndTotal()
    {
        NMInfoHero hero = await Hero(InfoBaselineCatalog.FullFilmId);
        NMFacts facts = Assert.IsType<NMFacts>(hero.Info[0].Props);

        Assert.Null(facts.Have);
        Assert.Null(facts.Total);
    }

    [Fact]
    public async Task InfoHero_TagListsCarryTheirKindAndTheLinksListCarriesNone()
    {
        NMInfoHero hero = await Hero(InfoBaselineCatalog.FullFilmId);

        Assert.Equal("genre", TagList(hero, "info.genres").Kind);
        Assert.Equal("keyword", TagList(hero, "info.keywords").Kind);
        Assert.Null(
            TagLists(hero).Single(tags => tags.Header!.Key == "library.base.external_links").Kind
        );
    }

    [Fact]
    public async Task InfoHero_HoldsTheWriterAndTheDirectorOfTheTitle()
    {
        NMInfoHero hero = await Hero(InfoBaselineCatalog.FullFilmId);

        Assert.Equal(
            [("Wes Writer", "/person/7602")],
            TagList(hero, "info.writer").Items!.Select(tag => (tag.Name, tag.Link))
        );
        Assert.Equal(
            [("Dana Director", "/person/7601")],
            TagList(hero, "info.director").Items!.Select(tag => (tag.Name, tag.Link))
        );
    }

    [Fact]
    public async Task InfoHero_APersonWhoWritesAndDirectsAFilm_IsNamedInBothLists()
    {
        NMInfoHero hero = await Hero(InfoBaselineCatalog.OfflineFilmId);

        Assert.Equal("Bo Both", TagList(hero, "info.writer").Items!.Single().Name);
        Assert.Equal("Bo Both", TagList(hero, "info.director").Items!.Single().Name);
    }

    [Fact]
    public async Task InfoHero_InfoItems_FollowTheOrderOfTheInfoPage()
    {
        NMInfoHero hero = await Hero(InfoBaselineCatalog.FullFilmId);

        Assert.Equal(
            [
                "NMFacts",
                "NMOverview",
                "NMTags",
                "NMTags",
                "NMTags",
                "NMTags",
                "NMTags",
                "NMTags",
                "NMCredit",
            ],
            hero.Info.Select(item => item.Component)
        );
        Assert.Equal(
            [
                "info.genres",
                "info.writer",
                "info.director",
                "info.keywords",
                "info.companies",
                "library.base.external_links",
            ],
            TagLists(hero).Select(tags => tags.Header!.Key)
        );
    }

    [Fact]
    public async Task InfoHero_ForAShow_KeepsTheCreatorsAndTheNetworks()
    {
        NMInfoHero hero = await Hero(InfoBaselineCatalog.ShowId, TvKind);

        Assert.Equal(
            [
                "info.genres",
                "info.writers",
                "info.creators",
                "info.directors",
                "info.keywords",
                "info.networks",
                "info.companies",
                "library.base.external_links",
            ],
            TagLists(hero).Select(tags => tags.Header!.Key)
        );
    }

    [Fact]
    public async Task InfoHero_People_AreListedByNameWithoutAPhoto()
    {
        NMInfoHero hero = await Hero(InfoBaselineCatalog.FullFilmId);

        Assert.All(TagList(hero, "info.director").Items!, tag => Assert.Null(tag.Image));
    }

    [Fact]
    public async Task InfoHero_Backdrop_IsTheFirstOneWithoutALanguage()
    {
        NMInfoHero hero = await Hero(InfoBaselineCatalog.FullFilmId);

        Assert.Equal("/backdrop-none.jpg", Assert.IsType<NMBackdrop>(hero.Backdrop!.Props).Src);
    }

    [Fact]
    public async Task InfoHero_Backdrop_OfATitleWithoutAnUntaggedOne_IsTheTitleBackdrop()
    {
        NMInfoHero hero = await Hero(InfoBaselineCatalog.StartedFilmId);

        Assert.Equal("/backdrop-604.jpg", Assert.IsType<NMBackdrop>(hero.Backdrop!.Props).Src);
    }

    [Fact]
    public async Task InfoHero_PosterOfAMovie_HoldsNoHaveOfTotalCount()
    {
        NMInfoHero hero = await Hero(InfoBaselineCatalog.FullFilmId);

        NMCard poster = Assert.IsType<NMCard>(hero.Poster!.Props);

        Assert.Null(poster.HaveItems);
        Assert.Null(poster.NumberOfItems);
    }

    [Fact]
    public void Pictured_PosterThatPlays_SaysSoToAScreenReader()
    {
        PageCard card = new()
        {
            Id = "1",
            Kind = MovieKind,
            Title = "Made-up Film",
            Link = "/movie/1",
        };

        NMCard plays = Assert.IsType<NMCard>(
            HeroParts.Pictured(card, backdrop: null, "/movie/1/watch").Poster!.Props
        );
        NMCard opens = Assert.IsType<NMCard>(
            HeroParts.Pictured(card, backdrop: null).Poster!.Props
        );

        Assert.Equal("common.play", plays.A11y?.Label?.Key);
        Assert.Null(opens.A11y?.Label);
    }

    [Fact]
    public async Task InfoHero_PosterOfAShow_HoldsNoCountAndNoNameStrip()
    {
        NMInfoHero hero = await Hero(InfoBaselineCatalog.ShowId, TvKind);

        NMCard poster = Assert.IsType<NMCard>(hero.Poster!.Props);

        Assert.Null(poster.NumberOfItems);
        Assert.Null(poster.HaveItems);
        Assert.Equal(string.Empty, poster.Title);
    }

    [Fact]
    public async Task InfoHero_ExternalLinksOfAMovie_HoldTmdbAndImdb()
    {
        NMInfoHero hero = await Hero(InfoBaselineCatalog.FullFilmId);

        Assert.Equal(
            [
                ("TheMovieDb", "https://themoviedb.org/movie/601"),
                ("IMDb", "https://imdb.com/title/tt0000601"),
            ],
            TagList(hero, "library.base.external_links").Items!.Select(tag => (tag.Name, tag.Link))
        );
    }

    [Fact]
    public async Task InfoHero_ExternalLinksOfATitleWithoutIds_HoldOnlyTmdb()
    {
        NMInfoHero hero = await Hero(InfoBaselineCatalog.OfflineFilmId);

        Assert.Equal(
            [("TheMovieDb", "https://themoviedb.org/movie/602")],
            TagList(hero, "library.base.external_links").Items!.Select(tag => (tag.Name, tag.Link))
        );
    }

    [Fact]
    public async Task InfoHero_ExternalLinksOfAShow_HoldTmdbImdbAndTvdb()
    {
        NMInfoHero hero = await Hero(InfoBaselineCatalog.ShowId, TvKind);

        Assert.Equal(
            [
                ("TheMovieDb", "https://themoviedb.org/tv/2001"),
                ("IMDb", "https://imdb.com/title/tt0002001"),
                ("TheTvDb", "https://thetvdb.com/?tab=series&id=2001001&lid=eng"),
            ],
            TagList(hero, "library.base.external_links").Items!.Select(tag => (tag.Name, tag.Link))
        );
    }

    [Fact]
    public async Task InfoHero_EndsWithTheTmdbCredit()
    {
        NMInfoHero hero = await Hero(InfoBaselineCatalog.FullFilmId);

        Assert.Equal("info.tmdb_credit", Assert.IsType<NMCredit>(hero.Info[^1].Props).Line!.Key);
    }

    [Fact]
    public void InfoHero_ListsEveryTextOfItsNewPartsAsWords()
    {
        PageWordTableAttribute table = typeof(InfoPageController)
            .Assembly.GetCustomAttributes<PageWordTableAttribute>()
            .Single(each => each.Page == typeof(InfoPageController).FullName);
        IReadOnlyList<string> words = Assert.IsAssignableFrom<IReadOnlyList<string>>(
            table.Table.GetProperty(nameof(IPageWords.PageWords))?.GetValue(null)
        );

        Assert.Subset(
            words.ToHashSet(),
            new HashSet<string>
            {
                "components.cards.watch",
                "components.buttons.resume",
                "library.base.not_available",
                "info.unavailable",
                "library.base.watch_options",
                "library.base.watch_trailer",
                "components.cards.mark_as_watched",
                "components.buttons.share",
                "components.buttons.add_to_list",
                "components.cards.more_options",
                "library.base.rescan_files",
                "library.base.refresh_metadata",
                "library.base.add_movie",
                "library.base.add_tv",
                "library.base.delete_movie",
                "library.base.delete_tv",
                "library.base.show_missing_episodes",
                "library.base.edit_on_tmdb",
                "library.base.external_links",
            }
        );
        Assert.DoesNotContain(words, word => word.Contains("min left"));
    }

    [Fact]
    public async Task Posters_HoldTheEnglishAndUntaggedPostersByVote()
    {
        NMCarousel? row = await InfoPage().Posters(MovieKind, "601");

        Assert.Equal(
            ["/poster-en.jpg", "/x-601.jpg"],
            Pictures(row).Select(picture => picture.Poster)
        );
        Assert.Equal("info.posters", row!.Title!.Key);
    }

    [Fact]
    public async Task PictureRows_HoldPictureCardsThatOpenNoPage()
    {
        List<NMCard> pictures =
        [
            .. Pictures(await InfoPage().Posters(MovieKind, "601")),
            .. Pictures(await InfoPage().Backdrops(MovieKind, "601")),
        ];

        Assert.Equal(4, pictures.Count);
        Assert.All(pictures, picture => Assert.Equal("image", picture.Kind));
        Assert.All(pictures, picture => Assert.Null(picture.Link));
    }

    [Fact]
    public async Task PictureRows_CarryTheStoredColorsOfEachPicture()
    {
        NMCard poster = Pictures(await InfoPage().Posters(MovieKind, "601"))[0];
        NMCard backdrop = Pictures(await InfoPage().Backdrops(MovieKind, "601"))[0];

        Assert.Equal(InfoBaselineCatalog.PictureColor, poster.ColorPalette?.Poster?.DarkVibrant);
        Assert.Equal(
            InfoBaselineCatalog.PictureColor,
            backdrop.ColorPalette?.Backdrop?.DarkVibrant
        );
    }

    [Fact]
    public async Task Backdrops_HoldTheEnglishAndUntaggedBackdropsByVote()
    {
        NMCarousel? row = await InfoPage().Backdrops(MovieKind, "601");

        Assert.Equal(
            ["/backdrop-en.jpg", "/backdrop-none.jpg"],
            Pictures(row).Select(picture => picture.Backdrop)
        );
        Assert.Equal("info.backdrops", row!.Title!.Key);
    }

    [Fact]
    public async Task Posters_OfATitleWithoutPosters_AreLeftOut()
    {
        NMCarousel row = (await InfoPage().Posters(MovieKind, "603"))!;

        Assert.Null(PageDatabases.AsSent(row, Screen.Desktop));
    }

    [Fact]
    public async Task Backdrops_OfATitleWithoutBackdrops_AreLeftOut()
    {
        NMCarousel row = (await InfoPage().Backdrops(MovieKind, "603"))!;

        Assert.Null(PageDatabases.AsSent(row, Screen.Desktop));
    }

    [Fact]
    public void ImageRows_SitAfterTheCrewAndBeforeTheRecommendations()
    {
        List<string> slots =
        [
            .. typeof(InfoPageController)
                .GetMethods()
                .Where(method => method.GetCustomAttribute<SlotAttribute>() is not null)
                .OrderBy(method => method.MetadataToken)
                .Select(method => method.Name),
        ];

        Assert.Equal(
            [
                "BigPicture",
                "InfoHero",
                "Seasons",
                "WriterAndDirector",
                "Cast",
                "Crew",
                "Posters",
                "Backdrops",
                "Recommendations",
                "Similar",
            ],
            slots
        );
    }
}
