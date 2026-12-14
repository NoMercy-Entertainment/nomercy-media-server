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
using NoMercy.Database.Queries.Titles;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Domain;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Changes;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;

namespace NoMercy.Pages.Media.Info;

/// <summary>
/// The info page of a movie or show: its head with the like and watch list buttons, then one row per
/// block today's GET /movie/{id} and GET /tv/{id} carry. Nothing shows for a title the user cannot see.
/// </summary>
public abstract class InfoPage(TitleInfoQueries info, TitleQueries titles) : MediaPage
{
    public const string CastTitle = "Cast";
    public const string CrewTitle = "Crew";
    public const string RecommendationsTitle = "Recommendations";
    public const string SimilarTitle = "Similar";
    public const string SeasonsTitle = "Seasons";

    protected abstract string Kind { get; }

    private Guid UserId => ClientInfo.Account.UserId();

    // The watch list has no change sender yet (change owed), so only the like moves the head live.
    [Slot]
    [UpdateOn(When.PageLoad), UpdateOn<Library>, UpdateOn<VideoLike>]
    [Words(TitleActions.FavoriteTitle, TitleActions.WatchListTitle)]
    public async Task<NMHomeCard?> Head(string id)
    {
        TitleCardRow? row = await info.Card(UserId, Kind, NumberOf(id), ClientInfo.Language, Aborted);
        if (row is null)
            return null;

        PageCard card = PageCard.Of(row);
        Uri link = new(card.Link, UriKind.Relative);

        return KitCards
            .HomeCard(HeroCard.Of(card))
            .WithActions(
                TitleActions.Like(link, await titles.IsLiked(UserId, Kind, row.Id, Aborted)),
                TitleActions.WatchList(link, await info.OnWatchList(UserId, Kind, row.Id, Aborted))
            );
    }

    [Slot]
    [UpdateOn(When.PageLoad)]
    [Words(CastTitle)]
    public async Task<NMCarousel?> Cast(string id) =>
        CardRows.Of(CastTitle, (await info.Cast(UserId, Kind, NumberOf(id), Aborted)).Select(PageCard.Of));

    [Slot]
    [UpdateOn(When.PageLoad)]
    [Words(CrewTitle)]
    public async Task<NMCarousel?> Crew(string id) =>
        CardRows.Of(CrewTitle, (await info.Crew(UserId, Kind, NumberOf(id), Aborted)).Select(PageCard.Of));

    [Slot]
    [UpdateOn<Library>]
    [Words(RecommendationsTitle)]
    public Task<NMCarousel?> Recommendations(string id) =>
        Related(RecommendationsTitle, RelatedKind.Recommendations, id);

    [Slot]
    [UpdateOn<Library>]
    [Words(SimilarTitle)]
    public Task<NMCarousel?> Similar(string id) => Related(SimilarTitle, RelatedKind.Similar, id);

    // The season card opens the show on that season, as today's seasons row does.
    [Slot]
    [UpdateOn(When.PageLoad)]
    [Words(SeasonsTitle)]
    public async Task<NMCarousel?> Seasons(string id) =>
        CardRows.Of(
            SeasonsTitle,
            (await info.Seasons(UserId, Kind, NumberOf(id), Aborted)).Select(season =>
                PageCard.Of(season, NumberOf(id))
            )
        );

    private async Task<NMCarousel?> Related(string title, RelatedKind related, string id) =>
        CardRows.Of(
            title,
            (
                await info.Related(UserId, related, Kind, NumberOf(id), ClientInfo.Language, Aborted)
            ).Select(PageCard.Of)
        );

    private static int NumberOf(string id) => RouteId.Number(id);
}

/// <summary>A movie as a Rune page, beside today's GET /movie/{id}.</summary>
[Tags("Media")]
[Page("pages/movie/{id}")]
public class MovieInfoPageController(TitleInfoQueries info, TitleQueries titles)
    : InfoPage(info, titles)
{
    protected override string Kind => MediaTypes.MovieMediaType;
}

/// <summary>A show as a Rune page, beside today's GET /tv/{id}.</summary>
[Tags("Media")]
[Page("pages/tv/{id}")]
public class TvInfoPageController(TitleInfoQueries info, TitleQueries titles)
    : InfoPage(info, titles)
{
    protected override string Kind => MediaTypes.TvMediaType;
}
