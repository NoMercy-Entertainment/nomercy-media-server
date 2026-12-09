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
using I18N.DotNet;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NoMercy.Api.Components;
using NoMercy.Api.DTOs.Media.Components;
using NoMercy.Api.Services;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Extensions;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;
using UserData = NoMercy.Database.Models.Users.UserData;

namespace NoMercy.Api.Controllers.V1.Media;

/// <summary>
/// The home page as a Rune page, beside today's GET /home, which the Play app keeps reading.
/// A client that sends the Rune-Device header asks this one.
/// </summary>
[ApiVersion(1.0)]
[Tags("Media")]
[Authorize]
[Authorize(Policy = "MediaAccess")]
[Page("pages/home", Title = "Home")]
public class HomePageController(HomeService home) : PageController
{
    private Task<HomePageData>? _data;

    // Every slot of one request reads the same load.
    private Task<HomePageData> Data() =>
        _data ??= home.GetHomePageData(
            ClientInfo.Account.Id,
            ClientInfo.Language,
            ClientInfo.Country,
            ClientInfo.Device.Screen == Screen.Desktop
        );

    // Every key this page sends as a Text. A genre name is data and is not in the list.
    internal static readonly string[] Words =
    [
        "No libraries yet",
        "Create your first library to get started.",
        "Ask the server owner to add a library.",
        "Scanning your libraries",
        "Content will appear as it's found. This usually takes a few minutes.",
        "Your music is in Music",
        "This server has music libraries only. Open Music to start listening.",
        "Continue watching",
        "Latest in {library}",
        "See all",
        "Show All",
        "Toggle seen",
        "Favorite",
    ];

    // The words above in the language of the request. English has an empty table: the key is the text.
    [HttpGet("translations")]
    public Translations Translations()
    {
        ILocalizer localizer = LocalizationHelper.CurrentLocalizer;

        return new()
        {
            Language = ClientInfo.Language,
            Texts = Words
                .Select(key => (key, text: localizer.Localize(key)))
                .Where(word => word.text != word.key)
                .ToDictionary(word => word.key, word => word.text),
        };
    }

    [HttpGet]
    public Task<PageAnswer> Index() =>
        Page(NothingToShow, HomeCard, Hero, ContinueWatching, LatestInLibraries, Genres);

    // Words for a server with nothing to show yet; empty when there are titles.
    [Slot]
    [ApiExplorerSettings(IgnoreApi = true)]
    [UpdateOn<Library>]
    public async Task<NMEmptyState?> NothingToShow()
    {
        HomePageData data = await Data();

        return data.Content switch
        {
            HomeContent.NoLibraries => ClientInfo.Account.Can(Permission.Moderator)
                ? new NMEmptyState()
                    .WithTitle("No libraries yet")
                    .WithMessage("Create your first library to get started.")
                : new NMEmptyState()
                    .WithTitle("No libraries yet")
                    .WithMessage("Ask the server owner to add a library."),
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
    [ApiExplorerSettings(IgnoreApi = true)]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Desktop)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    public async Task<NMHomeCard?> HomeCard()
    {
        HomePageData data = await Data();
        HomeCardData? hero = data.Hero;

        if (hero is null)
            return null;

        NMHomeCard card = new NMHomeCard()
            .WithTitle(hero.Title ?? string.Empty)
            .WithOverview(hero.Overview ?? string.Empty)
            .WithBackdrop(hero.Backdrop ?? string.Empty)
            .WithPoster(hero.Poster ?? string.Empty)
            .WithPosterIsTextless(hero.PosterIsTextless)
            .WithLogo(hero.Logo ?? string.Empty)
            .WithColorPalette(hero.ColorPalette)
            .WithLink(hero.Link?.OriginalString ?? string.Empty);

        // Today only the desktop home card has these two buttons, between play and info.
        return ClientInfo.Device.Screen == Screen.Desktop && hero.Link is { } link
            ? card.WithActions(Seen(link), Like(link, data.HeroIsLiked))
            : card;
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
    [ApiExplorerSettings(IgnoreApi = true)]
    [ShowFor(Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    public async Task<NMHero?> Hero()
    {
        HomeCardData? hero = (await Data()).Hero;

        return hero is null
            ? null
            : new NMHero()
                .WithTitle(hero.Title ?? string.Empty)
                .WithOverview(hero.Overview ?? string.Empty)
                .WithBackdrop(hero.Backdrop ?? string.Empty)
                .WithLogo(hero.Logo ?? string.Empty)
                .WithColorPalette(hero.ColorPalette);
    }

    // Empty for a new user. The slot is there all the same.
    [Slot("continue")]
    [ApiExplorerSettings(IgnoreApi = true)]
    [UpdateOn(When.PageLoad), UpdateOn<UserData>]
    public async Task<NMCarousel> ContinueWatching() =>
        new NMCarousel()
            .WithTitle("Continue watching")
            .WithItems((await Data()).ContinueWatching.Select(Card));

    // Desktop only: the phone and TV clients lay their library rows out themselves.
    [Slot]
    [ApiExplorerSettings(IgnoreApi = true)]
    [ShowFor(Screen.Desktop)]
    [UpdateOn<Library>]
    public async Task<IEnumerable<NMCarousel>> LatestInLibraries() =>
        (await Data()).LibraryRows.Select(Row);

    [Slot]
    [ApiExplorerSettings(IgnoreApi = true)]
    [UpdateOn<Library>]
    public async Task<IEnumerable<NMCarousel>> Genres() => (await Data()).GenreRows.Select(Row);

    // A TV or cast row ends with a "Show All" card; the other screens write "See all" next to the title.
    private NMCarousel Row(HomeRow row) =>
        new NMCarousel()
            .WithId(row.Id)
            .WithTitle(row.Title)
            .WithMoreLink(row.MoreLink.OriginalString)
            .WithMoreLinkText(
                ClientInfo.Device.Screen is Screen.Tv or Screen.Cast ? "Show All" : "See all"
            )
            .WithItems(row.Items.Select(Card));

    private static NMCard Card(CardData data)
    {
        NMCard card = new NMCard().WithTitle(data.Title).WithKind(data.Type);

        if (data.Link is not null)
            card = card.WithLink(data.Link.OriginalString);
        if (data.Poster is not null)
            card = card.WithPoster(data.Poster);
        if (data.Backdrop is not null)
            card = card.WithBackdrop(data.Backdrop);
        if (data.Logo is not null)
            card = card.WithLogo(data.Logo);
        if (data.ColorPalette is not null)
            card = card.WithColorPalette(data.ColorPalette);
        if (data.HaveItems is { } have)
            card = card.WithHaveItems(have);
        if (data.NumberOfItems is { } number)
            card = card.WithNumberOfItems(number);
        if (data.Subtitle is not null)
            card = card.WithSubtitle(data.Subtitle);
        if (!string.IsNullOrEmpty(data.Overview))
            card = card.WithOverview(data.Overview);

        return card;
    }
}
