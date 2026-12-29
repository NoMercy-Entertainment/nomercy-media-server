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

using NoMercy.Database;
using NoMercy.Database.Models.Playlists;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Playlists;
using NoMercy.Events;
using NoMercy.Events.Media;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Changes;
using NoMercy.Pages.Media.Grids;
using NoMercy.Problems;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>One list shows all four kinds of title in its order, and its owner moves them.</summary>
[Trait("Category", "MediaPages")]
public class ListItemsTests
{
    private static readonly Guid ListId = new("00000000-0000-4000-8000-0000000000b1");
    private static readonly Ulid SpecialId = Ulid.Parse("01JZ0000000000000000000021");
    private static readonly Ulid FilmItem = Ulid.Parse("01JZ0000000000000000000031");
    private static readonly Ulid HiddenItem = Ulid.Parse("01JZ0000000000000000000032");
    private static readonly Ulid ShowItem = Ulid.Parse("01JZ0000000000000000000033");
    private static readonly Ulid EpisodeItem = Ulid.Parse("01JZ0000000000000000000034");
    private static readonly Ulid SpecialItemId = Ulid.Parse("01JZ0000000000000000000035");

    private readonly BudgetDatabase _media = new(movies: 1, shows: 1, extra: Seed);
    private readonly InMemoryEventBus _events = new();

    // Film 9000 of the shared seed sits in a library the caller cannot see.
    private static void Seed(MediaContext context) =>
        context.AddRange(
            new Special { Id = SpecialId, Title = "Made Up Special" },
            new SpecialItem { SpecialId = SpecialId, MovieId = 1001 },
            new UserPlaylist
            {
                Id = ListId,
                Name = "All kinds",
                UserId = BudgetDatabase.Caller,
            },
            Item(FilmItem, 0, PlaylistItemKind.Movie, movie: 1001),
            Item(HiddenItem, 1, PlaylistItemKind.Movie, movie: 9000),
            Item(ShowItem, 2, PlaylistItemKind.Tv, tv: 2001),
            Item(EpisodeItem, 3, PlaylistItemKind.Episode, episode: 20010),
            Item(SpecialItemId, 4, PlaylistItemKind.Special, special: SpecialId)
        );

    private static PlaylistItem Item(
        Ulid id,
        int order,
        PlaylistItemKind kind,
        int? movie = null,
        int? tv = null,
        int? episode = null,
        Ulid? special = null
    ) =>
        new()
        {
            Id = id,
            UserPlaylistId = ListId,
            Order = order,
            Kind = kind,
            MovieId = movie,
            TvId = tv,
            EpisodeId = episode,
            SpecialId = special,
        };

    private ListPageController Page(Guid? user = null, Screen screen = Screen.Tv) =>
        new(new PlaylistItemQueries(_media.Viewing(user)))
        {
            ControllerContext = PageDatabases.ContextFor(screen, user: user),
        };

    private async Task<List<NMTitleRow>> Rows(Screen screen = Screen.Desktop)
    {
        NMContainer rows = Assert.IsType<NMContainer>(
            await Page(screen: screen).Rows(ListId.ToString())
        );

        return [.. rows.Items.Select(item => Assert.IsType<NMTitleRow>(item.Props))];
    }

    private async Task<List<NMCard>> Cards()
    {
        NMGrid grid = Assert.IsType<NMGrid>(await Page().Grid(ListId.ToString()));

        return [.. grid.Items.Select(item => Assert.IsType<NMCard>(item.Props))];
    }

    private Task<List<ListItemRow>> Items() =>
        new PlaylistItemQueries(_media.Viewing()).Items(
            BudgetDatabase.Caller,
            ListId,
            "en",
            CancellationToken.None
        );

    private Task<WriteAnswer> Swap(Ulid item, Ulid with, Guid? user = null) =>
        Page(user)
            .Swap(
                ListId,
                new ListSwap { Item = item, With = with },
                new UserPlaylistEdits(_media),
                _events
            );

    [Fact]
    public async Task Grid_ShowsAFilmAShowAnEpisodeAndASpecial_WithoutTheHiddenFilm()
    {
        List<NMCard> cards = await Cards();

        Assert.Equal(["movie", "tv", "episode", "specials"], cards.Select(card => card.Kind));
        Assert.Equal(
            ["/movie/1001", "/tv/2001", "/tv/2001", $"/specials/{SpecialId}"],
            cards.Select(card => card.Link)
        );
    }

    [Theory]
    [InlineData(Screen.Desktop, "movieClap,monitor,playCircle,sparkles")]
    [InlineData(Screen.Phone, "playCircle,mediaPlayer,playOutline,check")]
    public async Task Rows_ShowEveryTitleInItsOrder_WithPlayAndTheOrderButtons(
        Screen screen,
        string icons
    )
    {
        List<NMTitleRow> rows = await Rows(screen);

        Assert.Equal(icons, string.Join(',', rows.Select(row => row.Icon)));
        Assert.Equal(
            ["/movie/1001", "/tv/2001", "/tv/2001", $"/specials/{SpecialId}"],
            rows.Select(row => row.Link)
        );
        Assert.All(rows, row =>
            Assert.Equal(
                ["play", "up", "down", "remove"],
                (row.Actions ?? []).Select(action => action.Id)
            )
        );
    }

    [Fact]
    public async Task Rows_PlayOpensThePlayer_AnEpisodeInItsShow()
    {
        List<NMTitleRow> rows = await Rows();

        Assert.Equal(
            [
                "/movie/1001/watch",
                "/tv/2001/watch",
                "/tv/2001/watch?season=1&episode=1",
                $"/specials/{SpecialId}/watch",
            ],
            rows.Select(row => row.Actions?[0].Action.Target)
        );
    }

    [Theory]
    [InlineData(1, ListItemActions.PlayTitle, false)]
    [InlineData(0, ListItemActions.NotPlayableTitle, true)]
    public async Task Play_IsDisabledWithoutAFile(int held, string title, bool isDisabled)
    {
        ListItemRow film = (await Items())[0];

        UiAction play = ListItemActions.Play(
            film with
            {
                Card = film.Card with { HaveItems = held },
            },
            Screen.Desktop
        );

        Assert.Equal((title, isDisabled), (play.Title?.Key, play.IsDisabled ?? false));
    }

    [Theory]
    [InlineData(Screen.Desktop, "movieClap", "play", "back,edit-list,delete-list")]
    [InlineData(Screen.Phone, "playCircle", "playOutline", "back,edit-list,delete-list")]
    [InlineData(Screen.Tablet, "playCircle", "playOutline", "back,edit-list,delete-list")]
    public async Task Page_HasTheIconsAndTheWayBackOfItsScreen(
        Screen screen,
        string kind,
        string play,
        string head
    )
    {
        NMTitleRow film = (await Rows(screen))[0];
        NMPageTitle? title = await Page(screen: screen).Title(ListId.ToString());

        Assert.Equal((kind, play), (film.Icon, film.Actions?[0].Icon));
        Assert.Equal(head, string.Join(',', title?.Actions?.Select(action => action.Id) ?? []));
    }

    [Fact]
    public async Task Rows_OfAListThatIsNotThere_AreNotShown()
    {
        Assert.Null(await Page(screen: Screen.Desktop).Rows("not-an-id"));
        Assert.Null(await Page(screen: Screen.Desktop).Rows(Guid.NewGuid().ToString()));
    }

    [Fact]
    public async Task Items_AnEpisodeKnowsItsPlaceInTheShow()
    {
        ListItemRow episode = Assert.Single(await Items(), item => item.Id == EpisodeItem);

        Assert.Equal(new EpisodePlace(2001, 1, 1), episode.Episode);
        Assert.Equal(("One", 1), (episode.Card.Title, episode.Card.HaveItems));
    }

    [Fact]
    public async Task Menu_MovesPastTheHiddenFilm_AndStopsAtTheEnds()
    {
        List<NMCard> cards = await Cards();
        UiAction[] first = [.. cards[0].Menu ?? []];
        UiAction[] last = [.. cards[^1].Menu ?? []];
        ListSwap down = Assert.IsType<ListSwap>(first[1].Action.Body);

        Assert.Equal(["up", "down", "remove"], first.Select(action => action.Id));
        Assert.Equal((FilmItem, ShowItem), (down.Item, down.With));
        Assert.True(first[0].IsDisabled);
        Assert.True(last[1].IsDisabled);
        Assert.Equal(
            (ListItemActions.RemoveKind, $"/playlists/{ListId}/items/{FilmItem}"),
            (first[2].Action.Kind, first[2].Action.Target)
        );
    }

    [Fact]
    public async Task Swap_TradesTwoPlaces_AndTellsTheOwner()
    {
        List<VideoListChangedEvent> told = [];
        using IDisposable listener = _events.Subscribe<VideoListChangedEvent>(
            (changed, _) =>
            {
                told.Add(changed);
                return Task.CompletedTask;
            }
        );

        WriteAnswer answer = await Swap(FilmItem, ShowItem);

        Assert.Equal(["VideoList"], answer.Change?.Changed ?? []);
        Assert.Equal(
            [ShowItem, FilmItem, EpisodeItem, SpecialItemId],
            (await Items()).Select(item => item.Id)
        );
        Assert.Equal((BudgetDatabase.Caller, ListId), (Assert.Single(told).UserId, told[0].ListId));
    }

    [Fact]
    public async Task Swap_OfAnItemThatIsNotOnTheList_IsNotFoundAndMovesNothing()
    {
        await Assert.ThrowsAsync<ServerError>(() => Swap(FilmItem, Ulid.NewUlid()));

        Assert.Equal(FilmItem, (await Items())[0].Id);
    }

    [Fact]
    public async Task Swap_ByAnotherUser_IsNotFoundAndMovesNothing()
    {
        await Assert.ThrowsAsync<ServerError>(() => Swap(FilmItem, ShowItem, Guid.NewGuid()));

        Assert.Equal(FilmItem, (await Items())[0].Id);
    }
}
