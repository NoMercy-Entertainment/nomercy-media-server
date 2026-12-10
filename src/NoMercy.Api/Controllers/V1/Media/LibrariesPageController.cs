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
using NoMercy.Api.Components;
using NoMercy.Api.DTOs.Media;
using NoMercy.Api.Services;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Domain;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Database.Queries.Titles;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;
using UserData = NoMercy.Database.Models.Users.UserData;

namespace NoMercy.Api.Controllers.V1.Media;

/// <summary>
/// The library overview as a Rune page, beside today's GET /libraries/mobile and /libraries/tv,
/// which the Play app keeps reading.
/// </summary>
[Tags("Media Libraries")]
[Page("pages/libraries", Title = "Libraries")]
public class LibrariesPageController(
    LibraryPagesService pages,
    LibraryQueries queries,
    AnimeGroupRowsService animeRows
) : MediaPage
{
    // Today's /libraries/mobile sends a library with more titles than this to its letter page.
    private const int TitlesBeforeLetterPage = 500;

    // A random title above the rows, as on today's /libraries/mobile. A TV has none.
    [Slot]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Desktop)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    public async Task<NMHomeCard?> HomeCard() =>
        await pages.RandomCard(Aborted) is { } card ? KitCards.HomeCard(new(card)) : null;

    // The hero of a TV and a cast screen. It starts on the first card; the kit view follows the focus.
    [Slot]
    [ShowFor(Screen.Tv, Screen.Cast)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    public async Task<NMHero?> Hero()
    {
        LibraryOverview overview = await pages.Overview(Aborted);
        NmCardDto? first = overview
            .Libraries.SelectMany(entry => entry.Cards)
            .Concat(overview.Favorites)
            .Concat(overview.Collections)
            .Concat(overview.Specials)
            .FirstOrDefault();

        return first is null ? null : KitCards.Hero(new(first));
    }

    // One row per library. A library with many titles opens on its letter page.
    [Slot]
    [UpdateOn<Library>]
    public async Task<IEnumerable<NMCarousel>> Libraries()
    {
        bool onATv = ClientInfo.Device.Screen is Screen.Tv or Screen.Cast;
        Guid userId = ClientInfo.Account.UserId();
        List<LibraryRow> libraries = [
            .. (await queries.Libraries(userId, Aborted))
                .Where(library => onATv || library.Type != MediaTypes.MusicMediaType),
        ];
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
            .Select(library =>
                new NMCarousel()
                    .WithId($"library_{library.Id}")
                    .WithTitle(NoMercy.Rune.Words.Verbatim(library.Title))
                    .WithMoreLink(
                        (!onATv && library.Titles > TitlesBeforeLetterPage) switch
                        {
                            true => $"/libraries/{library.Id}/letter/A",
                            false => $"/libraries/{library.Id}",
                        }
                    )
                    .WithItems(cards[library.Id].Select(card => KitCards.Card(new(card))))
            );
    }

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
    public async Task<IEnumerable<NMCarousel>> Anime() =>
        (
            await animeRows.LoadAsync(
                ClientInfo.Account.UserId(),
                ClientInfo.Language,
                await pages.Overview(Aborted),
                NMCarousel.MostItems(ClientInfo.Device.Screen),
                Aborted
            )
        ).Select(group =>
            new NMCarousel()
                .WithId(group.Id)
                .WithTitle(new Text(group.Title))
                .WithMoreLink(group.Link)
                .WithItems(group.Cards.Select(KitCards.GroupCard))
        );

    // Favorites, the user's lists, collections and specials, in the order of today's routes.
    [Slot]
    [UpdateOn<Library>, UpdateOn<UserData>]
    [Words("Favorites", "My Lists", "Collections", "Specials")]
    public async Task<IEnumerable<NMCarousel>> Sections()
    {
        LibraryOverview overview = await pages.Overview(Aborted);

        return
        [
            Row("library_favorites", "Favorites", "/favorites", overview.Favorites),
            Row("library_lists", "My Lists", "/lists", overview.MyLists),
            Row("library_collections", "Collections", "/collection", overview.Collections),
            Row("library_specials", "Specials", "/specials", overview.Specials),
        ];
    }

    // The kit row fits itself to the screen: its see-all words, how many cards a TV shows,
    // and that a TV leaves an empty row out.
    private static NMCarousel Row(
        string id,
        Text title,
        string link,
        IEnumerable<NmCardDto> cards
    ) =>
        new NMCarousel()
            .WithId(id)
            .WithTitle(title)
            .WithMoreLink(link)
            .WithItems(cards.Select(card => KitCards.Card(new(card))));
}
