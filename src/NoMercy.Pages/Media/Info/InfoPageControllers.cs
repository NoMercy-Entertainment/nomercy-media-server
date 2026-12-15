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
using NoMercy.Pages.Media.Watch;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;
using UserData = NoMercy.Database.Models.Users.UserData;

namespace NoMercy.Pages.Media.Info;

/// <summary>The info page of a movie or a show: the hero, then one row per block.</summary>
[Tags("Media")]
[Page("pages/{kind:regex(^(movie|tv)$)}/{id}")]
public class InfoPageController(InfoPageProvider infoPageProvider, WatchResumeSettings resume)
    : MediaPage
{
    private Guid UserId => ClientInfo.Account.UserId();

    // No header words here: each tag list and row knows its kind; NMTags and NMCarousel declare the words.
    [Slot]
    [UpdateOn(When.PageLoad), UpdateOn<Library>, UpdateOn<VideoLike>, UpdateOn<WatchList>]
    [Words(TitleActions.FavoriteTitle, TitleActions.WatchListTitle)]
    public async Task<NMInfoHero> InfoHero(string kind, string id)
    {
        // One query: the title, its facts and the user's like and watch list state.
        (TitleCardRow title, TitleHeadFacts facts, bool liked, bool onWatchList) =
            await infoPageProvider.Hero(
                UserId,
                kind,
                RouteId.Number(id),
                ClientInfo.Language,
                ClientInfo.Country,
                Aborted
            );

        // Our slots, our rules: each part is made from its data; missing data shows a placeholder.
        return new NMInfoHero()
            .WithBackdrop(NMBackdrop.From(title.Backdrop))
            .WithLogo(NMLogo.From(title.Logo))
            .WithPoster(NMPoster.From(title))
            .WithTitle(NMTitle.From(title.Title))
            .WithControls(Controls(title.Link, liked, onWatchList))
            .WithInfo(InfoItems(title, facts));
    }

    // The like and watch list buttons, each with the user's own state.
    private static UiAction[] Controls(string cardLink, bool liked, bool onWatchList)
    {
        Uri link = new(cardLink, UriKind.Relative);

        return
        [
            TitleActions.Like(link, liked),
            TitleActions.WatchList(link, onWatchList),
        ];
    }

    // The info pieces in the hero, top to bottom.
    private static Component[] InfoItems(TitleCardRow title, TitleHeadFacts facts) =>
        [
            NMFacts.From(facts),
            NMOverview.From(title.Overview),
            NMTags.From(facts.Genres),
            NMTags.From(facts.Keywords),
            NMTags.From(facts.Creators),
            NMTags.From(facts.Companies),
            NMTags.From(facts.Networks),
            NMTags.From(facts.Providers),
        ];

    // The season card opens the show on that season, as today's seasons row does.
    [Slot]
    [When(MediaTypes.TvMediaType)]
    [UpdateOn(When.PageLoad)]
    public async Task<NMCarousel?> Seasons(string kind, string id)
    {
        int showId = RouteId.Number(id);
        List<SeasonRow> seasons = await infoPageProvider.Seasons(UserId, kind, showId, Aborted);

        return CardRows.From(
            RowKind.Seasons,
            seasons.Select(season => PageCard.From(season, showId))
        );
    }

    [Slot]
    [When(MediaTypes.TvMediaType)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>, UpdateOn<UserData>]
    public async Task<NMCarousel?> Episodes(string id)
    {
        List<EpisodeRow> episodes = await infoPageProvider.Episodes(
            UserId,
            RouteId.Number(id),
            ClientInfo.Language,
            Aborted
        );

        return NMCarousel.From(
            RowKind.Episodes,
            episodes.Select(episode => EpisodeCards.From(episode, resume.RolloverPercent))
        );
    }

    [Slot]
    [UpdateOn(When.PageLoad)]
    public async Task<NMCarousel?> Cast(string kind, string id)
    {
        List<PersonRow> people = await infoPageProvider.Cast(
            UserId,
            kind,
            RouteId.Number(id),
            Aborted
        );

        return CardRows.From(RowKind.Cast, people.Select(PageCard.From));
    }

    [Slot]
    [UpdateOn(When.PageLoad)]
    public async Task<NMCarousel?> Crew(string kind, string id)
    {
        List<PersonRow> people = await infoPageProvider.Crew(
            UserId,
            kind,
            RouteId.Number(id),
            Aborted
        );

        return CardRows.From(RowKind.Crew, people.Select(PageCard.From));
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
            UserId,
            related,
            kind,
            RouteId.Number(id),
            ClientInfo.Language,
            Aborted
        );

        return CardRows.From(row, titles.Select(PageCard.From));
    }
}
