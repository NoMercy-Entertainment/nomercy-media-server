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
using NoMercy.Database.Queries.Anime;
using NoMercy.Database.Queries.Genres;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Database.Queries.Overview;
using NoMercy.Database.Queries.Titles;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Extensions;
using NoMercy.Pages.Media.Cards;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;
using UserData = NoMercy.Database.Models.Users.UserData;

namespace NoMercy.Pages.Media.Libraries;

/// <summary>
/// The library overview as a Rune page, beside today's GET /libraries/mobile and /libraries/tv,
/// which the Play app keeps reading.
/// </summary>
[Tags("Media Libraries")]
[Page("pages/libraries", Title = "nav.libraries")]
public class LibrariesPageController(
    LibraryQueries queries,
    OverviewQueries overview,
    GenreQueries genres,
    AnimeGroupQueries anime,
    AnimeCarouselSettings animeOrder,
    TimeProvider time
) : MediaPage
{
    private Task<List<LibraryCards>>? _libraries;
    private Task<OverviewSections>? _sections;

    private bool OnATv => ClientInfo.Device.Screen is Screen.Tv or Screen.Cast;

    // Every slot of one request reads the same loads.
    private Task<List<LibraryCards>> LibraryLoad() => _libraries ??= LoadLibrariesAsync();

    private Task<OverviewSections> SectionLoad() => _sections ??= LoadSectionsAsync();

    // A random title above the rows, as on today's /libraries/mobile. A TV has none.
    [Slot]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Desktop)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    public async Task<NMHomeCard?> HomeCard()
    {
        IEnumerable<TitleCardRow> titled = (await HomeCardTitles()).Where(row =>
            !string.IsNullOrWhiteSpace(row.Title)
        );
        TitleCardRow? pick = RowOrder
            .Sort("libraries_card", titled, row => $"{row.Kind}/{row.Id}")
            .FirstOrDefault();

        return pick switch
        {
            null => null,
            _ => KitCards.HomeCard(HeroCard.From(PageCard.From(pick))),
        };
    }

    // A title asked alone is on screen already, so the card keeps it.
    private Task<List<TitleCardRow>> HomeCardTitles() =>
        AskedThing switch
        {
            null => overview.RandomTitles(ClientInfo.Language, RowOrder.Seed, Aborted),
            { } asked => genres.Cards(
                Shown.NumbersOf(asked, MediaTypes.MovieMediaType),
                Shown.NumbersOf(asked, MediaTypes.TvMediaType),
                ClientInfo.Language,
                Aborted
            ),
        };

    // The hero of a TV and a cast screen. It starts on the first card; the kit view follows the focus.
    [Slot]
    [ShowFor(Screen.Tv, Screen.Cast)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    public async Task<NMHero?> Hero()
    {
        PageCard? first = (await LibraryLoad())
            .SelectMany(entry => entry.Cards)
            .Select(PageCard.From)
            .FirstOrDefault();

        if (first is null)
        {
            OverviewSections sections = await SectionLoad();
            first = sections
                .Favorites.Concat(sections.Collections)
                .Concat(sections.Specials)
                .FirstOrDefault();
        }

        return first switch
        {
            null => null,
            _ => KitCards.Hero(HeroCard.From(first)),
        };
    }

    // One row per library. A library with many titles opens on its letter page.
    [Slot]
    [UpdateOn<Library>]
    public async Task<IEnumerable<NMCarousel>> Libraries() =>
        (await LibraryLoad()).Select(entry =>
            new NMCarousel()
                .WithId($"library_{entry.Library.Id}")
                .WithTitle(Words.Verbatim(entry.Library.Title))
                .WithMoreLink(LibraryLinks.MoreLink(entry.Library.Id, entry.Library.Titles, !OnATv))
                .WithItems(entry.Cards.Select(card => KitCards.Card(PageCard.From(card))))
        );

    // The anime themes, demographics and seasons, each a row of the kit's group cards, after the libraries as today.
    [Slot]
    [UpdateOn<Library>]
    [Words(
        "library.base.anime_themes",
        "library.base.anime_demographics",
        "library.base.anime_seasons",
        KitCards.GroupItems,
        KitCards.Winter,
        KitCards.Spring,
        KitCards.Summer,
        KitCards.Fall
    )]
    public async Task<IEnumerable<NMCarousel>> Anime()
    {
        bool hasVideo = (await LibraryLoad()).Any(entry =>
            entry.Library.Type != MediaTypes.MusicMediaType
        );
        if (!hasVideo || !await anime.AnyThemedTitles(Aborted))
            return [];

        // Each query opens its own context, so the three kinds load at once.
        List<AnimeGroupRow>[] groupsPerRow = await Task.WhenAll(
            AnimeRows.Select(row => AnimeGroups(row.Kind))
        );

        return AnimeRows
            .Zip(groupsPerRow)
            .Where(pair => pair.Second.Count > 0)
            .Select(pair => AnimeRow(pair.First, pair.Second));
    }

    private static NMCarousel AnimeRow(
        (AnimeGroupKind Kind, string Id, Text Title) row,
        List<AnimeGroupRow> groups
    ) =>
        new NMCarousel()
            .WithId(row.Id)
            .WithTitle(row.Title)
            .WithMoreLink($"/anime/{PageGroup.PathOf(row.Kind)}")
            .WithItems(groups.Select(group => KitCards.GroupCard(PageGroup.From(group))));

    // The groups of one kind in the stored order, as many as a row of this screen holds.
    private async Task<List<AnimeGroupRow>> AnimeGroups(AnimeGroupKind kind) =>
        await anime.Rows(
            ClientInfo.Account.UserId(),
            kind,
            await animeOrder.Order(kind, Aborted),
            DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime),
            NMCarousel.MostItems(ClientInfo.Device.Screen),
            ClientInfo.Language,
            Aborted
        );

    // The anime rows in the order of today's /libraries routes; a kind with no group has no row.
    private static readonly (AnimeGroupKind Kind, string Id, Text Title)[] AnimeRows =
    [
        (AnimeGroupKind.Theme, "anime_themes", "library.base.anime_themes"),
        (AnimeGroupKind.Demographic, "anime_demographics", "library.base.anime_demographics"),
        (AnimeGroupKind.Season, "anime_seasons", "library.base.anime_seasons"),
    ];

    // Favorites, the user's lists, collections and specials, in the order of today's routes.
    [Slot]
    [UpdateOn<Library>, UpdateOn<UserData>]
    [Words(
        "library.base.favorites",
        "library.base.my_lists",
        "library.base.collections",
        "library.base.specials"
    )]
    public async Task<IEnumerable<NMCarousel>> Sections()
    {
        OverviewSections sections = await SectionLoad();

        return
        [
            Row("library_favorites", "library.base.favorites", "/favorites", sections.Favorites),
            Row("library_lists", "library.base.my_lists", "/lists", sections.MyLists),
            Row(
                "library_collections",
                "library.base.collections",
                "/collection",
                sections.Collections
            ),
            Row("library_specials", "library.base.specials", "/specials", sections.Specials),
        ];
    }

    // The kit row fits itself to the screen: its see-all words, how many cards a TV shows,
    // and that a TV leaves an empty row out.
    private static NMCarousel Row(
        string id,
        Text title,
        string link,
        IEnumerable<PageCard> cards
    ) =>
        new NMCarousel()
            .WithId(id)
            .WithTitle(title)
            .WithMoreLink(link)
            .WithItems(cards.Select(KitCards.Card));

    // A TV has the music libraries too.
    private async Task<List<LibraryCards>> LoadLibrariesAsync()
    {
        IEnumerable<LibraryRow> shown = (await queries.Libraries(Aborted)).Where(library =>
            OnATv || library.Type != MediaTypes.MusicMediaType
        );

        // Each library row opens its own context, so the rows load at once, in library order.
        return [.. await Task.WhenAll(shown.Select(LibraryCardsOf))];
    }

    private async Task<LibraryCards> LibraryCardsOf(LibraryRow library) =>
        new(
            library,
            await queries.NewestInLibrary(
                library.Id,
                ClientInfo.Language,
                NMCarousel.MostItems(ClientInfo.Device.Screen),
                Aborted
            )
        );

    // Favorites by title and one card per link, as today's overview sorts them.
    private async Task<OverviewSections> LoadSectionsAsync()
    {
        Guid userId = ClientInfo.Account.UserId();
        string language = ClientInfo.Language;
        int take = NMCarousel.MostItems(ClientInfo.Device.Screen);

        // Each section query opens its own context, so the four load at once.
        Task<List<OverviewCardRow>> favoritesLoad = overview.Favorites(userId, language, Aborted);
        Task<List<OverviewCardRow>> listsLoad = overview.Playlists(userId, Aborted);
        Task<List<OverviewCardRow>> collectionsLoad = overview.Collections(language, take, Aborted);
        Task<List<OverviewCardRow>> specialsLoad = overview.Specials(take, Aborted);
        await Task.WhenAll(favoritesLoad, listsLoad, collectionsLoad, specialsLoad);

        return new(
            SortedFavorites(await favoritesLoad),
            [.. (await listsLoad).Select(PageCard.From)],
            [.. (await collectionsLoad).Select(PageCard.From)],
            [.. (await specialsLoad).Select(PageCard.From)]
        );
    }

    private static List<PageCard> SortedFavorites(List<OverviewCardRow> favorites) =>
        [
            .. favorites
                .Select(PageCard.From)
                .OrderBy(card => card.Title, StringComparer.OrdinalIgnoreCase)
                .DistinctBy(card => card.Link),
        ];
}

/// <summary>One library of the overview with the newest cards of its row.</summary>
public sealed record LibraryCards(LibraryRow Library, List<TitleCardRow> Cards);

/// <summary>The rows after the libraries, read once per request.</summary>
public sealed record OverviewSections(
    IReadOnlyList<PageCard> Favorites,
    IReadOnlyList<PageCard> MyLists,
    IReadOnlyList<PageCard> Collections,
    IReadOnlyList<PageCard> Specials
);
