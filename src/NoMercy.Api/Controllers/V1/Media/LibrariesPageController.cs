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

using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NoMercy.Api.Components;
using NoMercy.Api.DTOs.Media;
using NoMercy.Api.Services;
using NoMercy.Data.Repositories;
using NoMercy.Kit.Own;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;
using UserData = NoMercy.Database.Models.Users.UserData;

namespace NoMercy.Api.Controllers.V1.Media;

/// <summary>
/// The library overview as a Rune page, beside today's GET /libraries/mobile and /libraries/tv,
/// which the Play app keeps reading.
/// </summary>
[ApiVersion(1.0)]
[Tags("Media Libraries")]
[Authorize]
[Authorize(Policy = "MediaAccess")]
[Page("pages/libraries", Title = "Libraries")]
public class LibrariesPageController(
    LibraryPagesService pages,
    ILibraryRepository libraries,
    AnimeGroupRowsService animeRows
) : PageController
{
    // The numbers of today's routes: /libraries/tv shows 6 cards a row, /libraries/mobile 10.
    private const int CardsOnATv = 6;
    private const int CardsOnOtherScreens = 10;

    // Today's /libraries/mobile sends a library with more titles than this to its letter page.
    private const int TitlesBeforeLetterPage = 500;

    private Task<LibraryOverview>? _overview;

    private bool IsTv => ClientInfo.Device.Screen is Screen.Tv or Screen.Cast;

    // Every slot of one request reads the same load. A TV has the music libraries too, as today.
    private Task<LibraryOverview> Overview() =>
        _overview ??= pages.LoadOverviewAsync(
            ClientInfo.Account.Id,
            ClientInfo.Language,
            ClientInfo.Country,
            IsTv ? CardsOnATv : CardsOnOtherScreens,
            library => IsTv || library.Type != "music",
            HttpContext.RequestAborted
        );

    // Every key this page sends as a Text. A library name is data and is not in the list.
    internal static readonly string[] Words =
    [
        "Favorites",
        "My Lists",
        "Collections",
        "Specials",
        "See all",
        "Show All",
        "Anime Themes",
        "Anime Demographics",
        "Anime Seasons",
        KitCards.GroupItems,
        .. KitCards.SeasonWords.Values,
    ];

    [HttpGet("translations")]
    public Translations Translations() => KitCards.Translations(ClientInfo.Language, Words);

    [HttpGet]
    public Task<PageAnswer> Index() => Page(HomeCard, Hero, Libraries, Anime, Sections);

    // A random title above the rows, as on today's /libraries/mobile. A TV has none.
    [Slot]
    [ApiExplorerSettings(IgnoreApi = true)]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Desktop)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    public async Task<NMHomeCard?> HomeCard()
    {
        NmCardDto? card = await pages.RandomCardAsync(
            ClientInfo.Account.Id,
            ClientInfo.Language,
            ClientInfo.Country,
            HttpContext.RequestAborted
        );

        return card is null ? null : KitCards.HomeCard(new(card));
    }

    // The hero of a TV and a cast screen. It starts on the first card; the kit view follows the focus.
    [Slot]
    [ApiExplorerSettings(IgnoreApi = true)]
    [ShowFor(Screen.Tv, Screen.Cast)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    public async Task<NMHero?> Hero()
    {
        LibraryOverview overview = await Overview();
        NmCardDto? first = overview
            .Libraries.SelectMany(entry => entry.Cards)
            .Concat(overview.Favorites)
            .Concat(overview.Collections)
            .Concat(overview.Specials)
            .FirstOrDefault();

        return first is null ? null : KitCards.Hero(new(first));
    }

    [Slot]
    [ApiExplorerSettings(IgnoreApi = true)]
    [UpdateOn<Library>]
    public async Task<IEnumerable<NMCarousel>> Libraries()
    {
        LibraryOverview overview = await Overview();
        Dictionary<Ulid, int> titles = IsTv
            ? []
            : await libraries.GetLibraryItemCountsAsync(
                ClientInfo.Account.Id,
                HttpContext.RequestAborted
            );

        return Shown(
            overview.Libraries.Select(entry =>
                Row(
                    $"library_{entry.Library.Id}",
                    NoMercy.Rune.Words.Verbatim(entry.Library.Title),
                    titles.GetValueOrDefault(entry.Library.Id) > TitlesBeforeLetterPage
                        ? $"/libraries/{entry.Library.Id}/letter/A"
                        : $"/libraries/{entry.Library.Id}",
                    entry.Cards
                )
            )
        );
    }

    // The anime themes, demographics and seasons, each a row of the kit's group cards, after the libraries as today.
    [Slot]
    [ApiExplorerSettings(IgnoreApi = true)]
    [UpdateOn<Library>]
    public async Task<IEnumerable<NMCarousel>> Anime() =>
        (
            await animeRows.LoadAsync(
                ClientInfo.Account.Id,
                ClientInfo.Language,
                await Overview(),
                IsTv ? CardsOnATv : CardsOnOtherScreens,
                HttpContext.RequestAborted
            )
        ).Select(group =>
            new NMCarousel()
                .WithId(group.Id)
                .WithTitle(new Text(group.Title))
                .WithMoreLink(group.Link)
                .WithMoreLinkText(IsTv ? "Show All" : "See all")
                .WithItems(group.Cards.Select(KitCards.GroupCard))
        );

    // Favorites, the user's lists, collections and specials, in the order of today's routes.
    [Slot]
    [ApiExplorerSettings(IgnoreApi = true)]
    [UpdateOn<Library>, UpdateOn<UserData>]
    public async Task<IEnumerable<NMCarousel>> Sections() =>
        Shown(
            LibraryPagesService
                .SectionCarousels(await Overview(), withIds: true)
                .Select(section =>
                    Row(
                        (string)section.Id!,
                        new Text(section.Title),
                        section.MoreLink!.OriginalString,
                        section.Items
                    )
                )
        );

    // Today's /libraries/tv leaves a row with no card out; /libraries/mobile sends it.
    private IEnumerable<NMCarousel> Shown(IEnumerable<NMCarousel> rows) =>
        IsTv ? rows.Where(row => row.Items.Count > 0) : rows;

    private NMCarousel Row(string id, Text title, string moreLink, IEnumerable<NmCardDto> cards) =>
        new NMCarousel()
            .WithId(id)
            .WithTitle(title)
            .WithMoreLink(moreLink)
            .WithMoreLinkText(IsTv ? "Show All" : "See all")
            .WithItems(
                (IsTv ? cards.Take(CardsOnATv) : cards).Select(card => KitCards.Card(new(card)))
            );
}
