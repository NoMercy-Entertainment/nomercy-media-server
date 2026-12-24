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
using NoMercy.Database.Queries.Libraries;
using NoMercy.Database.Queries.People;
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Queries.TvShows;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Domain;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Changes;
using NoMercy.Pages.Media.Watch;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;
using UserData = NoMercy.Database.Models.Users.UserData;

namespace NoMercy.Pages.Media.Info;

/// <summary>The info page of a movie or a show: the hero, then one row per block.</summary>
[Tags("Media")]
[Page("pages/{kind:regex(^(movie|tv)$)}/{id}")]
public class InfoPageController(
    InfoPageProvider infoPageProvider,
    WatchResumeSettings resumeSettings,
    TimeProvider time
) : MediaPage
{
    public const string WriterAndDirectorTitle = "Writer & Director";

    private Task<InfoHeroRow?>? _hero;

    // One query for the page: the title, its facts, the viewer's lists and the like and watch list state.
    private Task<InfoHeroRow?> HeroLoad(string kind, string id) =>
        _hero ??= infoPageProvider.Hero(kind, RouteId.Number(id), Aborted);

    // The big picture of a TV page stands still, as on its home; the buttons are the first row under it.
    [Slot]
    [ShowFor(Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    public async Task<NMHero?> BigPicture(string kind, string id) =>
        (await HeroLoad(kind, id))?.ToBigPicture();

    [Slot]
    [NotFoundWhenEmpty]
    [UpdateOn(When.PageLoad), UpdateOn<Library>, UpdateOn<VideoLike>, UpdateOn<WatchList>]
    [Words(
        TitleActions.FavoriteTitle,
        TitleActions.WatchListTitle,
        TitleActions.RemoveWatchListTitle,
        TitleActions.PlayTitle,
        TitleActions.ResumeTitle,
        TitleActions.NotAvailableTitle,
        TitleActions.UnavailableTitle,
        TitleActions.WatchOptionsTitle,
        TitleActions.TrailerTitle,
        TitleActions.SeenTitle,
        TitleActions.ShareTitle,
        TitleActions.AddToListTitle,
        TitleActions.NoListsTitle,
        TitleActions.ManageTitle,
        TitleActions.MoreTitle,
        TitleActions.RescanTitle,
        TitleActions.RefreshTitle,
        TitleActions.DeleteTitle,
        TitleActions.EditTitle,
        TitleActions.DeleteConfirm,
        TitleActions.AddToLibraryTitle,
        TitleActions.MissingTitle,
        InfoHeroView.ExternalLinksTitle,
        InfoHeroView.CreditLine
    )]
    public async Task<NMInfoHero?> InfoHero(string kind, string id)
    {
        InfoHeroRow? hero = await HeroLoad(kind, id);
        string manage = kind switch
        {
            MediaTypes.TvMediaType => MediaPermissionKeys.TvManage,
            _ => MediaPermissionKeys.MoviesManage,
        };

        HeroViewer viewer = new(
            ClientInfo.Device.Screen,
            ClientInfo.Account.Can(manage),
            ClientInfo.Account.Can(MediaPermissionKeys.HistoryWrite)
        );

        if (viewer.ManagesOnDesktop)
        {
            List<LibraryMenuRow> libraries = await infoPageProvider.LibrariesFor(kind, Aborted);
            viewer = viewer with { Libraries = libraries };
        }

        // No title for this viewer: no hero, so the page answers 404.
        return hero?.ToInfoHero(kind, viewer);
    }

    // Today the apps open the season the viewer is in and mark the next episode; the desktop page does neither.
    [Slot]
    [When(MediaTypes.TvMediaType)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>, UpdateOn<UserData>]
    [Words(SeasonPicker.NextTitle)]
    public async Task<NMRowPicker?> Seasons(string kind, string id)
    {
        Screen screen = ClientInfo.Device.Screen;
        ShowSeasons show = await infoPageProvider.Seasons(RouteId.Number(id), screen, Aborted);

        return SeasonPicker.From(
            show,
            screen,
            resumeSettings.RolloverPercent,
            time.GetUtcNow().UtcDateTime
        );
    }

    // The TV hero has no tag lists, so its makers have a row of their own.
    [Slot]
    [ShowFor(Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    [Words(WriterAndDirectorTitle)]
    public async Task<NMCarousel?> WriterAndDirector(string kind, string id)
    {
        List<PersonRow> people = await infoPageProvider.WriterAndDirector(
            kind,
            RouteId.Number(id),
            Aborted
        );

        return CardRows.From(WriterAndDirectorTitle, people.Select(PageCard.From));
    }

    [Slot]
    [UpdateOn(When.PageLoad)]
    public async Task<NMCarousel?> Cast(string kind, string id)
    {
        List<PersonRow> people = await infoPageProvider.Cast(kind, RouteId.Number(id), Aborted);

        return CardRows.From(RowKind.Cast, people.Select(PageCard.From));
    }

    [Slot]
    [UpdateOn(When.PageLoad)]
    public async Task<NMCarousel?> Crew(string kind, string id)
    {
        List<PersonRow> people = await infoPageProvider.Crew(kind, RouteId.Number(id), Aborted);

        return CardRows.From(RowKind.Crew, people.Select(PageCard.From));
    }

    // The TV page ends at the crew, as today: the picture and related rows are for the other screens.
    [Slot]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Desktop)]
    [UpdateOn(When.PageLoad)]
    public Task<NMCarousel?> Posters(string kind, string id) =>
        Pictures(RowKind.Posters, kind, id, InfoPageProvider.PosterType, KitCards.Poster);

    [Slot]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Desktop)]
    [UpdateOn(When.PageLoad)]
    public Task<NMCarousel?> Backdrops(string kind, string id) =>
        Pictures(RowKind.Backdrops, kind, id, InfoPageProvider.BackdropType, KitCards.Backdrop);

    // An empty row is left out by its definition, so a title without pictures has no row.
    private async Task<NMCarousel?> Pictures(
        RowKind row,
        string kind,
        string id,
        string type,
        Func<TitlePicture, NMCard> card
    )
    {
        List<TitlePicture> pictures = await infoPageProvider.Images(
            kind,
            RouteId.Number(id),
            type,
            Aborted
        );

        return NMCarousel.From(row, pictures.Select(card));
    }

    [Slot]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Desktop)]
    [UpdateOn<Library>]
    public Task<NMCarousel?> Recommendations(string kind, string id) =>
        Related(RowKind.Recommendations, RelatedKind.Recommendations, kind, id);

    [Slot]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Desktop)]
    [UpdateOn<Library>]
    public Task<NMCarousel?> Similar(string kind, string id) =>
        Related(RowKind.Similar, RelatedKind.Similar, kind, id);

    private async Task<NMCarousel?> Related(
        RowKind row,
        RelatedKind related,
        string kind,
        string id
    )
    {
        List<TitleCardRow> titles = await infoPageProvider.Related(
            related,
            kind,
            RouteId.Number(id),
            Aborted
        );

        return CardRows.From(row, titles.Select(RelatedCard));
    }

    // A card without counts has no mark of a complete title: a related row marks none, as today.
    private static PageCard RelatedCard(TitleCardRow title) =>
        PageCard.From(title) with
        {
            HaveItems = null,
            NumberOfItems = null,
        };
}
