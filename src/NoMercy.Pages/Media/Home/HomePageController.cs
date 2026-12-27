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
using NoMercy.Authorization;
using NoMercy.Database.Models;
using NoMercy.Database.Queries.Continue;
using NoMercy.Database.Queries.Genres;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Database.Queries.Titles;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Extensions;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Changes;
using NoMercy.Pages.Media.Libraries;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;
using UserData = NoMercy.Database.Models.Users.UserData;

namespace NoMercy.Pages.Media.Home;

/// <summary>
/// The home page as a Rune page, beside today's GET /home, which the Play app keeps reading.
/// A client that sends the Rune-Device header asks this one.
/// </summary>
[Tags("Media")]
[Page("pages/home", Title = "nav.home")]
public class HomePageController(
    LibraryQueries queries,
    GenreQueries genres,
    ContinueQueries continues,
    TitleQueries titles
) : MediaPage
{
    // Today's words of the button on the home card; the title page has its own.
    private const string SeenTitle = "home.toggle_seen";

    private Task<HomeLoad>? _load;
    private Task<List<HomeRow>>? _latest;

    // Every slot of one request reads the same load.
    private Task<HomeLoad> Load() => _load ??= LoadAsync();

    // Words for a server with nothing to show yet; empty when there are titles.
    [Slot]
    [UpdateOn<Library>]
    [Words(
        "home.empty.no_libraries",
        "home.empty.create_first_library",
        "home.empty.ask_owner",
        "library.scanning.title",
        "library.scanning.message",
        "home.empty.music_only",
        "home.empty.music_only_message",
        "home.empty.add_library",
        "home.empty.open_music"
    )]
    public async Task<NMEmptyState?> NothingToShow() =>
        EmptyHome.For(
            (await Load()).Content,
            ClientInfo.Account.Can(MediaPermissionKeys.LibraryManage)
        );

    // The home card of a phone, a tablet and a desktop.
    // Another row order picks another title, so a like or a watched mark must not reload it.
    [Slot]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Desktop)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    [Words(SeenTitle, TitleActions.FavoriteTitle)]
    public async Task<NMHomeCard?> HomeCard()
    {
        HomeHero? hero = (await Load()).Hero;

        if (hero is null)
            return null;

        NMHomeCard card = KitCards.HomeCard(hero.Card);

        // Today only the desktop home card has these two buttons, between play and info.
        return ClientInfo.Device.Screen switch
        {
            Screen.Desktop => card.WithActions(await Seen(hero), await Like(hero)),
            _ => card,
        };
    }

    private async Task<UiAction> Like(HomeHero hero) =>
        TitleActions.Like(
            new Uri(hero.Card.Link, UriKind.Relative),
            await titles.IsLiked(hero.Kind, hero.Id, Aborted)
        );

    private async Task<UiAction?> Seen(HomeHero hero) =>
        ClientInfo.Account.Can(MediaPermissionKeys.HistoryWrite) switch
        {
            true => TitleActions
                .Seen(hero.Kind, hero.Id, await titles.IsWatched(hero.Kind, hero.Id, Aborted))
                .WithTitle(SeenTitle),
            false => null,
        };

    // The hero of a TV.
    [Slot]
    [ShowFor(Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    public async Task<NMHero?> Hero()
    {
        HomeHero? hero = (await Load()).Hero;

        return hero switch
        {
            null => null,
            _ => KitCards.Hero(hero.Card),
        };
    }

    // Empty for a new user. The slot is there all the same.
    // A TV leaves the row out while it is empty; its title must be in the words all the same.
    [Slot("continue")]
    [Words(
        "home.continue_watching",
        TitleActions.RemoveContinueTitle,
        TitleActions.RemoveContinueConfirm
    )]
    [UpdateOn(When.PageLoad), UpdateOn<UserData>]
    public async Task<NMCarousel> ContinueWatching()
    {
        NMCarousel row = new NMCarousel()
            .WithTitle("home.continue_watching")
            .WithItems(
                (await Load()).ContinueWatching.Select(card =>
                    KitCards
                        .Card(card)
                        .WithMenu(TitleActions.RemoveFromContinue(card.Kind, card.Id))
                )
            );

        return (await Chain()).Link(row, RowChain.ContinueId);
    }

    // A TV has none: it lays its library rows out itself.
    [Slot]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Desktop)]
    [UpdateOn<Library>]
    [Words(LatestInTitle)]
    public async Task<IEnumerable<NMCarousel>> LatestInLibraries()
    {
        List<HomeRow> rows = await Latest();
        RowChain chain = await Chain();

        return rows.Select(row => Row(row, chain));
    }

    private Task<List<HomeRow>> Latest() => _latest ??= LoadLatestAsync();

    private async Task<List<HomeRow>> LoadLatestAsync()
    {
        List<LibraryRow> libraries = await queries.Libraries(Aborted);
        Dictionary<Ulid, List<TitleCardRow>> cards = [];
        foreach (LibraryRow library in libraries)
            cards[library.Id] = await queries.NewestInLibrary(
                library.Id,
                ClientInfo.Language,
                UiLimits.MaximumCardsInCarousel,
                Aborted
            );

        return
        [
            .. libraries
                .Where(library => cards[library.Id].Count > 0)
                .Select(library => LatestIn(library, cards[library.Id])),
        ];
    }

    // The library rows of this screen, then the genre rows: the order they are on the page.
    private async Task<RowChain> Chain()
    {
        HomeLoad load = await Load();
        List<HomeRow> latest = ClientInfo.Device.Screen switch
        {
            Screen.Phone or Screen.Tablet or Screen.Desktop => await Latest(),
            _ => [],
        };

        return new(
            [.. latest.Concat(load.GenreRows).Select(row => row.Id)],
            load.ContinueWatching.Count > 0
        );
    }

    /// <summary>The server owns this phrase ("Latest in {library}"); I18N.xml holds it.</summary>
    public const string LatestInTitle = "library.base.latest_in";

    private static HomeRow LatestIn(LibraryRow library, List<TitleCardRow> cards) =>
        new(
            $"library_{library.Id}",
            new Text(LatestInTitle, new { library = library.Title }),
            LibraryLinks.MoreLink(library.Id, library.Titles),
            [.. cards.OrderByDescending(card => card.Added).Select(PageCard.From)]
        );

    [Slot]
    [UpdateOn<Library>]
    public async Task<IEnumerable<NMCarousel>> Genres()
    {
        RowChain chain = await Chain();

        return (await Load()).GenreRows.Select(row => Row(row, chain));
    }

    // The kit row fits itself to the screen: its see-all words and how many cards a TV shows.
    private static NMCarousel Row(HomeRow row, RowChain chain) =>
        chain
            .Link(new NMCarousel(), row.Id)
            .WithTitle(row.Title)
            .WithMoreLink(row.MoreLink)
            .WithItems(row.Items.Select(KitCards.Card));

    private async Task<HomeLoad> LoadAsync()
    {
        string language = ClientInfo.Language;
        List<LibraryRow> libraries = await queries.Libraries(Aborted);

        if (libraries.Sum(library => library.Titles) == 0)
            return HomeLoad.Empty(ContentOf(libraries));

        List<PageCard> continueWatching =
        [
            .. (await continues.ForViewer(Aborted)).Select(PageCard.From),
        ];
        List<HomeRow> genreRows = await GenreRows(language);

        IEnumerable<PageCard> titled = genreRows
            .SelectMany(row => row.Items)
            .Where(card => !string.IsNullOrWhiteSpace(card.Title));
        PageCard? first = RowOrder
            .Sort("home_card", titled, card => $"{card.Kind}/{card.Id}")
            .FirstOrDefault();

        if (first is null)
            return new(HomeContent.Titles, null, continueWatching, genreRows);

        return new(HomeContent.Titles, await HeroOf(first), continueWatching, genreRows);
    }

    private async Task<HomeHero> HeroOf(PageCard first)
    {
        int id = int.Parse(first.Id);
        HeroArt art = await titles.HeroArt(first.Kind, id, Aborted);
        HeroCard card = HeroCard.From(first) with
        {
            Poster = art.Poster ?? first.Poster,
            PosterIsTextless = art.PosterIsTextless,
            Logo = art.Logo ?? first.Logo,
        };

        return new(first.Kind, id, card);
    }

    // One row per genre with a playable title, by name; each row a random pick of its titles.
    private async Task<List<HomeRow>> GenreRows(string language)
    {
        Dictionary<int, List<GenreTitle>> picks = Picks(await genres.Titles(Aborted));
        List<GenreRow> named = await genres.Named(picks.Keys, language, Aborted);
        Dictionary<(string, int), PageCard> cards = await CardsOf(
            [.. picks.Values.SelectMany(titles => titles)],
            language
        );

        return
        [
            .. named
                .Take(UiLimits.MaximumItemsPerPage)
                .Select(genre => GenreRowOf(genre, picks[genre.Id], cards))
                .Where(row => row.Items.Count > 0),
        ];
    }

    // Shuffled from a fixed order, so one test seed gives the old and the new home the same rows.
    // A title asked alone is on screen already, so the pick is that title.
    private Dictionary<int, List<GenreTitle>> Picks(List<GenreTitle> all) =>
        all.Where(title => AskedThing is null || Shown.As(title.Kind, title.TitleId) == AskedThing)
            .GroupBy(title => title.GenreId)
            .ToDictionary(
                genre => genre.Key,
                genre =>
                    RowOrder
                        .Sort($"genre_{genre.Key}", genre.MoviesThenShowsById(), title =>
                            $"{title.Kind}/{title.TitleId}"
                        )
                        .Take(UiLimits.MaximumCardsInCarousel)
                        .ToList()
            );

    private async Task<Dictionary<(string, int), PageCard>> CardsOf(
        List<GenreTitle> picked,
        string language
    ) =>
        (
            await genres.Cards(
                [.. picked.Where(IsMovie).Select(title => title.TitleId).Distinct()],
                [
                    .. picked
                        .Where(title => !IsMovie(title))
                        .Select(title => title.TitleId)
                        .Distinct(),
                ],
                language,
                Aborted
            )
        ).ToDictionary(row => (row.Kind, row.Id), PageCard.From);

    private static HomeRow GenreRowOf(
        GenreRow genre,
        List<GenreTitle> picks,
        Dictionary<(string, int), PageCard> cards
    ) =>
        new(
            $"genre_{genre.Id}",
            Words.Verbatim(genre.Name),
            $"/genres/{genre.Id}",
            [
                .. picks
                    .Where(title => cards.ContainsKey((title.Kind, title.TitleId)))
                    .Select(title => cards[(title.Kind, title.TitleId)]),
            ]
        );

    private static bool IsMovie(GenreTitle title) => title.Kind == MediaTypes.MovieMediaType;

    private static HomeContent ContentOf(List<LibraryRow> libraries)
    {
        if (libraries.Count == 0)
            return HomeContent.NoLibraries;
        if (libraries.All(library => library.Type == MediaTypes.MusicMediaType))
            return HomeContent.MusicOnly;
        return HomeContent.Scanning;
    }
}

/// <summary>What the home holds: titles, or why it has none yet.</summary>
public enum HomeContent
{
    Titles,
    NoLibraries,
    Scanning,
    MusicOnly,
}

/// <summary>One row of the home: a library's newest or a genre.</summary>
public sealed record HomeRow(string Id, Text Title, string MoreLink, IReadOnlyList<PageCard> Items);

/// <summary>The title the home leads with.</summary>
public sealed record HomeHero(string Kind, int Id, HeroCard Card);

/// <summary>Everything the home slots show, read once per request.</summary>
public sealed record HomeLoad(
    HomeContent Content,
    HomeHero? Hero,
    IReadOnlyList<PageCard> ContinueWatching,
    IReadOnlyList<HomeRow> GenreRows
)
{
    public static HomeLoad Empty(HomeContent content) => new(content, null, [], []);
}
