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
using NoMercy.Database.Queries.People;
using NoMercy.Database.Queries.Titles;
using NoMercy.Database.Queries.TvShows;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Domain;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Changes;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;

namespace NoMercy.Pages.Media.Info;

/// <summary>The info page of a movie or a show: the hero, then one row per block.</summary>
[Tags("Media")]
[Page("pages/{kind:regex(^(movie|tv)$)}/{id}")]
public class InfoPageController(InfoPageProvider infoPageProvider) : MediaPage
{
    [Slot]
    [NotFoundWhenEmpty]
    [UpdateOn(When.PageLoad), UpdateOn<Library>, UpdateOn<VideoLike>, UpdateOn<WatchList>]
    [Words(
        TitleActions.FavoriteTitle,
        TitleActions.WatchListTitle,
        TitleActions.PlayTitle,
        TitleActions.ResumeTitle,
        TitleActions.NotAvailableTitle,
        TitleActions.TrailerTitle,
        TitleActions.ShareTitle,
        TitleActions.AddToListTitle,
        TitleActions.NoListsTitle,
        TitleActions.ManageTitle,
        TitleActions.RescanTitle,
        TitleActions.RefreshTitle,
        TitleActions.DeleteTitle,
        TitleActions.EditTitle,
        TitleActions.DeleteConfirm,
        InfoHeroView.ExternalLinksTitle,
        InfoHeroView.CreditLine
    )]
    public async Task<NMInfoHero?> InfoHero(string kind, string id)
    {
        // One query: the title, its facts, the viewer's lists and the like and watch list state.
        InfoHeroRow? hero = await infoPageProvider.Hero(
            kind,
            RouteId.Number(id),
            ClientInfo.Language,
            Aborted
        );
        string manage = kind switch
        {
            MediaTypes.TvMediaType => MediaPermissionKeys.TvManage,
            _ => MediaPermissionKeys.MoviesManage,
        };

        // No title for this viewer: no hero, so the page answers 404.
        return hero?.ToInfoHero(kind, ClientInfo.Account.Can(manage));
    }

    // The season card opens the show on that season, as today's seasons row does.
    [Slot]
    [When(MediaTypes.TvMediaType)]
    [UpdateOn(When.PageLoad)]
    public async Task<NMCarousel?> Seasons(string kind, string id)
    {
        int showId = RouteId.Number(id);
        List<SeasonRow> seasons = await infoPageProvider.Seasons(kind, showId, Aborted);

        return CardRows.From(
            RowKind.Seasons,
            seasons.Select(season => PageCard.From(season, showId))
        );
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

    [Slot]
    [UpdateOn(When.PageLoad)]
    public Task<NMCarousel?> Posters(string kind, string id) =>
        Pictures(RowKind.Posters, kind, id, "poster", "2/3");

    [Slot]
    [UpdateOn(When.PageLoad)]
    public Task<NMCarousel?> Backdrops(string kind, string id) =>
        Pictures(RowKind.Backdrops, kind, id, "backdrop", "16/9");

    // An empty row is left out by its definition, so a title without pictures has no row.
    private async Task<NMCarousel?> Pictures(
        RowKind row,
        string kind,
        string id,
        string type,
        string ratio
    )
    {
        List<string> paths = await infoPageProvider.Images(kind, RouteId.Number(id), type, Aborted);

        return NMCarousel.From(
            row,
            paths.Select(path => new NMImage().WithSrc(path).WithAspectRatio(ratio))
        );
    }

    [Slot]
    [UpdateOn<Library>]
    public Task<NMCarousel?> Recommendations(string kind, string id) =>
        Related(RowKind.Recommendations, RelatedKind.Recommendations, kind, id);

    [Slot]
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

        return CardRows.From(row, titles.Select(PageCard.From));
    }
}
