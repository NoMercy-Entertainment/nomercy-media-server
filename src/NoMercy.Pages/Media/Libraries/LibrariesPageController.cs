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
[Page("pages/libraries", Title = "Libraries")]
public class LibrariesPageController(
    LibraryQueries queries,
    OverviewQueries overview,
    AnimeGroupQueries anime,
    AnimeCarouselSettings animeOrder,
    TimeProvider time
) : MediaPage
{
    // Today's /libraries/mobile sends a library with more titles than this to its letter page.
    private const int TitlesBeforeLetterPage = 500;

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
        TitleCardRow? pick = (
            await overview.RandomTitles(ClientInfo.Account.UserId(), ClientInfo.Language, Aborted)
        )
            .Where(row => !string.IsNullOrWhiteSpace(row.Title))
            .Randomize()
            .FirstOrDefault();

        return pick switch
        {
            null => null,
            _ => KitCards.HomeCard(HeroCard.Of(PageCard.Of(pick))),
        };
    }

    // The hero of a TV and a cast screen. It starts on the first card; the kit view follows the focus.
    [Slot]
    [ShowFor(Screen.Tv, Screen.Cast)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    public async Task<NMHero?> Hero()
    {
        PageCard? first = (await LibraryLoad())
            .SelectMany(entry => entry.Cards)
            .Select(PageCard.Of)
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
            _ => KitCards.Hero(HeroCard.Of(first)),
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
                .WithMoreLink(
                    (!OnATv && entry.Library.Titles > TitlesBeforeLetterPage) switch
                    {
                        true => $"/libraries/{entry.Library.Id}/letter/A",
                        false => $"/libraries/{entry.Library.Id}",
                    }
                )
                .WithItems(entry.Cards.Select(card => KitCards.Card(PageCard.Of(card))))
        );

    // The anime themes, demographics and seasons, each a row of the kit's group cards, after the libraries as today.
    [Slot]
    [UpdateOn<Library>]
    [Words(
        "Anime Themes",
        "Anime Demographics",
        "Anime Seasons",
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

        List<NMCarousel> rows = [];

        foreach ((AnimeGroupKind kind, string id, string title) in AnimeRows)
        {
            List<AnimeGroupRow> groups = await AnimeGroups(kind);
            if (groups.Count == 0)
                continue;

            rows.Add(
                new NMCarousel()
                    .WithId(id)
                    .WithTitle(new Text(title))
                    .WithMoreLink($"/anime/{PageGroup.PathOf(kind)}")
                    .WithItems(groups.Select(group => KitCards.GroupCard(PageGroup.Of(group))))
            );
        }

        return rows;
    }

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
    private static readonly (AnimeGroupKind Kind, string Id, string Title)[] AnimeRows =
    [
        (AnimeGroupKind.Theme, "anime_themes", "Anime Themes"),
        (AnimeGroupKind.Demographic, "anime_demographics", "Anime Demographics"),
        (AnimeGroupKind.Season, "anime_seasons", "Anime Seasons"),
    ];

    // Favorites, the user's lists, collections and specials, in the order of today's routes.
    [Slot]
    [UpdateOn<Library>, UpdateOn<UserData>]
    [Words("Favorites", "My Lists", "Collections", "Specials")]
    public async Task<IEnumerable<NMCarousel>> Sections()
    {
        OverviewSections sections = await SectionLoad();

        return
        [
            Row("library_favorites", "Favorites", "/favorites", sections.Favorites),
            Row("library_lists", "My Lists", "/lists", sections.MyLists),
            Row("library_collections", "Collections", "/collection", sections.Collections),
            Row("library_specials", "Specials", "/specials", sections.Specials),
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
        Guid userId = ClientInfo.Account.UserId();
        List<LibraryCards> rows = [];

        foreach (
            LibraryRow library in (await queries.Libraries(userId, Aborted)).Where(library =>
                OnATv || library.Type != MediaTypes.MusicMediaType
            )
        )
            rows.Add(
                new(
                    library,
                    await queries.NewestInLibrary(
                        userId,
                        library.Id,
                        ClientInfo.Language,
                        NMCarousel.MostItems(ClientInfo.Device.Screen),
                        Aborted
                    )
                )
            );

        return rows;
    }

    // Favorites by title and one card per link, as today's overview sorts them.
    private async Task<OverviewSections> LoadSectionsAsync()
    {
        Guid userId = ClientInfo.Account.UserId();
        string language = ClientInfo.Language;
        int take = NMCarousel.MostItems(ClientInfo.Device.Screen);

        List<OverviewCardRow> favorites = await overview.Favorites(userId, language, Aborted);
        List<OverviewCardRow> lists = await overview.Playlists(userId, Aborted);
        List<OverviewCardRow> collections = await overview.Collections(
            userId,
            language,
            take,
            Aborted
        );
        List<OverviewCardRow> specials = await overview.Specials(take, Aborted);

        return new(
            [
                .. favorites
                    .Select(PageCard.Of)
                    .OrderBy(card => card.Title, StringComparer.OrdinalIgnoreCase)
                    .DistinctBy(card => card.Link),
            ],
            [.. lists.Select(PageCard.Of)],
            [.. collections.Select(PageCard.Of)],
            [.. specials.Select(PageCard.Of)]
        );
    }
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
