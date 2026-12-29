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

using Microsoft.AspNetCore.Routing;
using NoMercy.Database;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.People;
using NoMercy.Database.Models.Playlists;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Database.Queries.Movies;
using NoMercy.Database.Queries.Music;
using NoMercy.Database.Queries.Overview;
using NoMercy.Database.Queries.People;
using NoMercy.Database.Queries.Playlists;
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Queries.TvShows;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Domain;
using NoMercy.Pages.Media.Grids;
using NoMercy.Pages.Media.Info;
using NoMercy.Pages.Media.Watch;
using NoMercy.Rune;
using NoMercy.Rune.Engine;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>Each new info, person, search and list page holds the data of the endpoint it sits beside, minus what the user may not see.</summary>
[Trait("Category", "MediaPages")]
public class MediaPageTests
{
    private const string Hidden = "404";

    private static readonly BudgetDatabase Source = MediaPageCatalog.Catalog;

    private const string MovieKind = MediaTypes.MovieMediaType;
    private const string TvKind = MediaTypes.TvMediaType;

    private static InfoPageController InfoPage() => InfoPages.On(Source);

    private static Microsoft.AspNetCore.Mvc.ControllerContext Context() =>
        PageDatabases.ContextFor(Screen.Desktop);

    private static List<NMCard> Cards(NMCarousel? row) =>
        [.. row?.Items.Select(item => Assert.IsType<NMCard>(item.Props)) ?? []];

    private static List<string> Ids(NMCarousel? row) =>
        [
            .. Cards(row)
                .Select(card => card.Link ?? "")
                .Select(link => link[(link.LastIndexOf('/') + 1)..]),
        ];

    private static List<string> Sorted(IEnumerable<int> ids) =>
        Sorted(ids.Select(id => id.ToString()));

    private static List<string> Sorted(IEnumerable<string> ids) => [.. ids.Order()];

    [Fact]
    public async Task MovieInfo_HoldsTheCastCrewAndRelatedOfTodaysEndpoint()
    {
        Movie? today = await new MovieQueries(Source).GetMovieDetailAsync(
            BudgetDatabase.Caller,
            401,
            "en",
            "US"
        );
        InfoPageController page = InfoPage();

        Assert.NotNull(today);
        Assert.Equal(
            Sorted(today.Cast.Select(cast => cast.PersonId)),
            Sorted(Ids(await page.Cast(MovieKind, "401")))
        );
        Assert.Equal(
            Sorted(today.Crew.Select(crew => crew.PersonId)),
            Sorted(Ids(await page.Crew(MovieKind, "401")))
        );
        Assert.Equal(
            Sorted(today.RecommendationFrom.Select(related => related.MediaId)),
            Sorted(Ids(await page.Recommendations(MovieKind, "401")))
        );
        // Today's answer drops every stored similar movie, because none carries an adult flag.
        Assert.NotEmpty(today.SimilarFrom);
        Assert.Empty(Ids(await page.Similar(MovieKind, "401")));
    }

    [Fact]
    public async Task RelatedRows_SendNoCount_SoNoCardIsMarkedAsComplete()
    {
        InfoPageController page = InfoPage();
        List<NMCard> cards =
        [
            .. Cards(await page.Recommendations(MovieKind, "401")),
            .. Cards(await page.Recommendations(TvKind, "2001")),
        ];

        Assert.NotEmpty(cards);
        Assert.All(cards, card => Assert.Null(card.HaveItems));
        Assert.All(cards, card => Assert.Null(card.NumberOfItems));
    }

    [Fact]
    public async Task MovieInfo_HasNoSeasons_ATvInfoHasThem()
    {
        Assert.Equal(
            ["InfoHero", "Cast", "Crew", "Posters", "Backdrops", "Recommendations", "Similar"],
            SlotNames(await WholePage(MovieKind, "401"))
        );
        Assert.Equal(
            [
                "InfoHero",
                "Seasons",
                "Cast",
                "Crew",
                "Posters",
                "Backdrops",
                "Recommendations",
                "Similar",
            ],
            SlotNames(await WholePage(TvKind, "2001"))
        );
    }

    // Movie 403 has no cast, crew, backdrops, recommendations or similar titles: the page keeps each slot, empty, for later updates.
    [Fact]
    public async Task MovieInfo_KeepsItsEmptySlotsOnThePage()
    {
        PageAnswer answer = await WholePage(MovieKind, "403");

        Assert.Equal(
            ["Cast", "Crew", "Backdrops", "Recommendations", "Similar"],
            answer
                .Slots.Where(slot => slot.Components.Count == 0)
                .Select(slot => slot.Link[(slot.Link.LastIndexOf('/') + 1)..])
        );
    }

    // The whole page as the engine builds it for a request with these route values.
    private static Task<PageAnswer> WholePage(string kind, string id)
    {
        InfoPageController page = InfoPage();
        Dictionary<string, object?> values = new() { ["kind"] = kind, ["id"] = id };
        page.HttpContext.Request.Path = $"/api/v1/pages/{kind}/{id}";
        page.ControllerContext.RouteData = new(new RouteValueDictionary(values));
        PageRenderer renderer = (PageRenderer)
            page.HttpContext.RequestServices.GetService(typeof(PageRenderer))!;

        return renderer.WholePage(page, values);
    }

    private static List<string> SlotNames(PageAnswer answer) =>
        [.. answer.Slots.Select(slot => slot.Link[(slot.Link.LastIndexOf('/') + 1)..])];

    [Fact]
    public async Task MovieInfo_ForATitleInAHiddenLibrary_ShowsNothing()
    {
        InfoPageController page = InfoPage();

        Assert.Null(await page.InfoHero(MovieKind, Hidden));
        Assert.Empty(Ids(await page.Cast(MovieKind, Hidden)));
        Assert.Empty(Ids(await page.Crew(MovieKind, Hidden)));
    }

    [Fact]
    public async Task TvInfo_HoldsItsSeasonsAndRelatedShows()
    {
        InfoPageController page = InfoPage();

        Assert.NotNull(await page.InfoHero(TvKind, "2001"));
        NMRowPicker? seasons = await page.Seasons(TvKind, "2001");
        Assert.Equal(
            ["{ number = 1 }", "{ number = 2 }"],
            seasons?.Rows.Select(row => $"{Assert.IsType<NMCarousel>(row.Props).Title?.Values}")
        );
        Assert.Equal(["7101"], Ids(await page.Cast(TvKind, "2001")));
    }

    // As today: a related show needs a poster, not a place in a library. Its own page is read from TMDB.
    [Fact]
    public async Task TvInfo_ListsRelatedShowsTheServerDoesNotHold()
    {
        List<NMCard> cards = Cards(await InfoPage().Recommendations(TvKind, "2001"));

        Assert.Equal(
            ["Held Related Show", "Related Show Elsewhere"],
            cards.Select(card => card.Title)
        );
        Assert.Equal(
            ["/tv/2002", $"/tv/{MediaPageCatalog.UnheldShow}"],
            cards.Select(card => card.Link)
        );
    }

    [Fact]
    public async Task Person_HoldsTheCreditsOfTodaysEndpointWithoutHiddenTitles()
    {
        Person? today = await new PersonQueries(Source).GetPersonWithCreditsAsync(7101);
        PersonPageController page = new(NoTmdb.PersonPage(Source.Viewing()))
        {
            ControllerContext = PageDatabases.ContextFor(Screen.Tv),
        };

        Assert.NotNull(today);
        Assert.Contains(Hidden, Sorted(today.Crews.Select(crew => crew.MovieId ?? 0)));
        Assert.Equal(["401"], Ids(await page.Directing("7101")));
        Assert.Equal(
            ["2001", "401"],
            Sorted(today.Casts.Select(cast => cast.MovieId ?? cast.TvId ?? 0))
        );
        Assert.Equal(["2001", "401"], Ids(await page.Acting("7101")).Order().ToList());
        // Today's TV names the character or the job under each card.
        Assert.All((await page.Directing("7101"))?.Items ?? [], card =>
            Assert.NotNull(Assert.IsType<NMCard>(card.Props).Subtitle)
        );
    }

    [Fact]
    public async Task Search_HoldsTheTitlesOfTodaysEndpointWithoutHiddenOnes()
    {
        VideoSearchResults today = await new LibraryRepository(Source).SearchVideoByTitleAsync(
            "delta"
        );
        SearchPageController page = new(
            new TitleSearchQueries(Source.Viewing()),
            new MusicSearchQueries(Source)
        )
        {
            ControllerContext = Context(),
        };

        List<string> found = GridPageDatabases.Ids(await page.Grid("delta")).Order().ToList();

        Assert.Contains(Hidden, Sorted(today.Movies.Select(movie => movie.Id)));
        Assert.Equal(Sorted(today.Movies.Select(movie => movie.Id).Where(id => id != 404)), found);
    }

    [Fact]
    public async Task Lists_HoldTheListsOfTodaysEndpoint()
    {
        List<string> today =
        [
            .. (
                await new UserPlaylistQueries(Source).GetUserPlaylistsAsync(BudgetDatabase.Caller)
            ).Select(list => list.Id.ToString()),
        ];
        ListsPageController page = new(new OverviewQueries(Source.Viewing()))
        {
            ControllerContext = Context(),
        };

        Assert.Equal([MediaPageCatalog.ListId.ToString()], today);
        Assert.Equal(today, GridPageDatabases.Ids(await page.Grid()));
    }

    [Fact]
    public async Task ListItems_HoldTheItemsOfTodaysEndpointWithoutHiddenTitles()
    {
        List<PlaylistItem>? today = await new UserPlaylistQueries(Source).GetPlaylistItemsAsync(
            MediaPageCatalog.ListId,
            BudgetDatabase.Caller,
            "en",
            "US"
        );
        ListPageController page = new(new PlaylistItemQueries(Source.Viewing()))
        {
            ControllerContext = Context(),
        };

        List<string> shown = GridPageDatabases.Ids(
            await page.Grid(MediaPageCatalog.ListId.ToString())
        );

        Assert.NotNull(today);
        Assert.Contains(404, today.Select(item => item.MovieId));
        Assert.Equal(["403", "2001", "401"], shown);
    }

    [Fact]
    public async Task ListItems_OfAListTheUserDoesNotOwn_AreNothing()
    {
        ListPageController page = new(new PlaylistItemQueries(Source.Viewing()))
        {
            ControllerContext = Context(),
        };

        Assert.Empty(
            GridPageDatabases.Ids(await page.Grid(MediaPageCatalog.ForeignListId.ToString()))
        );
    }
}
