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
using NoMercy.NmSystem.Configuration;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Extensions;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Changes;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;
using UserData = NoMercy.Database.Models.Users.UserData;

namespace NoMercy.Pages.Media.Home;

/// <summary>
/// The home page as a Rune page, beside today's GET /home, which the Play app keeps reading.
/// A client that sends the Rune-Device header asks this one.
/// </summary>
[Tags("Media")]
[Page("pages/home", Title = "Home")]
public class HomePageController(
    LibraryQueries queries,
    GenreQueries genres,
    ContinueQueries continues,
    TitleQueries titles
) : MediaPage
{
    private Task<HomeLoad>? _load;

    // Every slot of one request reads the same load.
    private Task<HomeLoad> Load() => _load ??= LoadAsync();

    // Words for a server with nothing to show yet; empty when there are titles.
    [Slot]
    [UpdateOn<Library>]
    [Words(
        "No libraries yet",
        "Create your first library to get started.",
        "Ask the server owner to add a library.",
        "Scanning your libraries",
        "Content will appear as it's found. This usually takes a few minutes.",
        "Your music is in Music",
        "This server has music libraries only. Open Music to start listening."
    )]
    public async Task<NMEmptyState?> NothingToShow()
    {
        HomeLoad data = await Load();

        return data.Content switch
        {
            HomeContent.NoLibraries => ClientInfo.Account.Can(MediaPermission.Moderator) switch
            {
                true => new NMEmptyState()
                    .WithTitle("No libraries yet")
                    .WithMessage("Create your first library to get started."),
                false => new NMEmptyState()
                    .WithTitle("No libraries yet")
                    .WithMessage("Ask the server owner to add a library."),
            },
            HomeContent.Scanning => new NMEmptyState()
                .WithTitle("Scanning your libraries")
                .WithMessage(
                    "Content will appear as it's found. This usually takes a few minutes."
                ),
            HomeContent.MusicOnly => new NMEmptyState()
                .WithTitle("Your music is in Music")
                .WithMessage(
                    "This server has music libraries only. Open Music to start listening."
                ),
            _ => null,
        };
    }

    // The home card of a phone, a tablet and a desktop.
    [Slot]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Desktop)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>, UpdateOn<VideoLike>]
    [Words("Toggle seen", "Favorite")]
    public async Task<NMHomeCard?> HomeCard()
    {
        HomeLoad data = await Load();
        HeroCard? hero = data.Hero;

        if (hero is null)
            return null;

        NMHomeCard card = KitCards.HomeCard(hero);
        Uri link = new(hero.Link, UriKind.Relative);

        // Today only the desktop home card has these two buttons, between play and info.
        return (ClientInfo.Device.Screen == Screen.Desktop) switch
        {
            true => card.WithActions(Seen(link), Like(link, data.HeroIsLiked)),
            false => card,
        };
    }

    // Today's button writes nothing (issue: toggle seen has no write), so it is drawn and cannot be pressed.
    private static UiAction Seen(Uri link) =>
        new UiAction
        {
            Id = "seen",
            Action = new() { Kind = "none", Target = link.OriginalString },
        }
            .WithTitle("Toggle seen")
            .WithIcon("check")
            .AsToggle(false)
            .Disabled();

    // The like address is the title's own address plus /like, as today's web client builds it.
    private static UiAction Like(Uri link, bool isLiked)
    {
        Uri address = new($"{link.OriginalString}/like", UriKind.Relative);

        return UiActions
            .Request("like", HttpMethod.Post, address, new { value = true })
            .WithTitle("Favorite")
            .WithIcon("heart")
            .AsToggle(
                isLiked,
                UiActions.Request("like", HttpMethod.Post, address, new { value = false })
            );
    }

    // The hero of a TV.
    [Slot]
    [ShowFor(Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    public async Task<NMHero?> Hero()
    {
        HeroCard? hero = (await Load()).Hero;

        return hero switch
        {
            null => null,
            _ => KitCards.Hero(hero),
        };
    }

    // Empty for a new user. The slot is there all the same.
    // A TV leaves the row out while it is empty; its title must be in the words all the same.
    [Slot("continue")]
    [Words("Continue watching")]
    [UpdateOn(When.PageLoad), UpdateOn<UserData>]
    public async Task<NMCarousel> ContinueWatching() =>
        new NMCarousel()
            .WithTitle("Continue watching")
            .WithItems((await Load()).ContinueWatching.Select(KitCards.Card));

    // Desktop only: the phone and TV clients lay their library rows out themselves.
    [Slot]
    [ShowFor(Screen.Desktop)]
    [UpdateOn<Library>]
    [Words("Latest in {library}")]
    public async Task<IEnumerable<NMCarousel>> LatestInLibraries()
    {
        Guid userId = ClientInfo.Account.UserId();
        List<LibraryRow> libraries = await queries.Libraries(userId, Aborted);
        Dictionary<Ulid, List<TitleCardRow>> cards = [];
        foreach (LibraryRow library in libraries)
            cards[library.Id] = await queries.NewestInLibrary(
                userId,
                library.Id,
                ClientInfo.Language,
                NMCarousel.MostItems(ClientInfo.Device.Screen),
                Aborted
            );

        return libraries
            .Where(library => cards[library.Id].Count > 0)
            .Select(library => Row(LatestIn(library, cards[library.Id])));
    }

    private static HomeRow LatestIn(LibraryRow library, List<TitleCardRow> cards) =>
        new(
            $"library_{library.Id}",
            new Text("Latest in {library}", new { library = library.Title }),
            (library.Titles > RuntimeServerSettings.Current.TitlesPerPage) switch
            {
                true => $"/libraries/{library.Id}/letter/A",
                false => $"/libraries/{library.Id}",
            },
            [.. cards.OrderByDescending(card => card.Added).Select(PageCard.Of)]
        );

    [Slot]
    [UpdateOn<Library>]
    public async Task<IEnumerable<NMCarousel>> Genres() => (await Load()).GenreRows.Select(Row);

    // The kit row fits itself to the screen: its see-all words and how many cards a TV shows.
    private static NMCarousel Row(HomeRow row) =>
        new NMCarousel()
            .WithId(row.Id)
            .WithTitle(row.Title)
            .WithMoreLink(row.MoreLink)
            .WithItems(row.Items.Select(KitCards.Card));

    private async Task<HomeLoad> LoadAsync()
    {
        Guid userId = ClientInfo.Account.UserId();
        string language = ClientInfo.Language;
        List<LibraryRow> libraries = await queries.Libraries(userId, Aborted);

        if (libraries.Sum(library => library.Titles) == 0)
            return HomeLoad.Empty(ContentOf(libraries));

        List<PageCard> continueWatching =
        [
            .. (await continues.ForUser(userId, Aborted)).Select(PageCard.Of),
        ];
        List<HomeRow> genreRows = await GenreRows(userId, language);

        PageCard? first = genreRows
            .SelectMany(row => row.Items)
            .Where(card => !string.IsNullOrWhiteSpace(card.Title))
            .Randomize()
            .FirstOrDefault();

        if (first is null)
            return new(HomeContent.Titles, null, false, continueWatching, genreRows);

        int id = int.Parse(first.Id);
        return new(
            HomeContent.Titles,
            await HeroOf(first, id, language),
            await titles.IsLiked(userId, first.Kind, id, Aborted),
            continueWatching,
            genreRows
        );
    }

    private async Task<HeroCard> HeroOf(PageCard first, int id, string language)
    {
        HeroArt art = await titles.HeroArt(first.Kind, id, language, Aborted);

        return HeroCard.Of(first) with
        {
            Poster = art.Poster ?? first.Poster,
            PosterIsTextless = art.PosterIsTextless,
            Logo = art.Logo ?? first.Logo,
        };
    }

    // One row per genre with a playable title, by name; each row a random pick of its titles.
    private async Task<List<HomeRow>> GenreRows(Guid userId, string language)
    {
        Dictionary<int, List<GenreTitle>> picks = Picks(await genres.Titles(userId, Aborted));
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
    private static Dictionary<int, List<GenreTitle>> Picks(List<GenreTitle> all) =>
        all.GroupBy(title => title.GenreId)
            .ToDictionary(
                genre => genre.Key,
                genre =>
                    genre
                        .MoviesThenShowsById()
                        .Randomize()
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
        ).ToDictionary(row => (row.Kind, row.Id), PageCard.Of);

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

/// <summary>Everything the home slots show, read once per request.</summary>
public sealed record HomeLoad(
    HomeContent Content,
    HeroCard? Hero,
    bool HeroIsLiked,
    IReadOnlyList<PageCard> ContinueWatching,
    IReadOnlyList<HomeRow> GenreRows
)
{
    public static HomeLoad Empty(HomeContent content) => new(content, null, false, [], []);
}
