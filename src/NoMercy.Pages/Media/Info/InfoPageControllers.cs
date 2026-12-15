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

/// <summary>A movie as a Rune page, beside today's GET /movie/{id}.</summary>
[Tags("Media")]
[Page("pages/movie/{id}")]
public class MovieInfoPageController(InfoPageProvider infoPageProvider) : InfoPage(infoPageProvider)
{
    protected override string Kind => MediaTypes.MovieMediaType;
}

/// <summary>A show as a Rune page, beside today's GET /tv/{id}.</summary>
[Tags("Media")]
[Page("pages/tv/{id}")]
public class TvInfoPageController : InfoPage
{
    private readonly InfoPageProvider infoPageProvider;
    private readonly WatchResumeSettings resume;

    public TvInfoPageController(InfoPageProvider infoPageProvider, WatchResumeSettings resume)
        : base(infoPageProvider)
    {
        this.infoPageProvider = infoPageProvider;
        this.resume = resume;
    }

    public const string EpisodesTitle = "Episodes";

    protected override string Kind => MediaTypes.TvMediaType;

    [Slot]
    [UpdateOn(When.PageLoad), UpdateOn<Library>, UpdateOn<UserData>]
    [Words(EpisodesTitle)]
    public async Task<NMCarousel?> Episodes(string id)
    {
        List<EpisodeRow> episodes = await infoPageProvider.Episodes(
            UserId,
            RouteId.Number(id),
            ClientInfo.Language,
            Aborted
        );
        if (episodes.Count == 0)
            return null;

        return new NMCarousel()
            .WithTitle(EpisodesTitle)
            .WithItems(
                episodes.Select(episode => EpisodeCards.Of(episode, resume.RolloverPercent))
            );
    }
}

/// <summary>
/// The info page of a movie or show: its head with the like and watch list buttons, then one row per
/// block today's GET /movie/{id} and GET /tv/{id} carry. Nothing shows for a title the user cannot see.
/// </summary>
public abstract class InfoPage(InfoPageProvider infoPageProvider) : MediaPage
{
    public const string CastTitle = "Cast";
    public const string CrewTitle = "Crew";
    public const string RecommendationsTitle = "Recommendations";
    public const string SimilarTitle = "Similar";
    public const string SeasonsTitle = "Seasons";

    protected abstract string Kind { get; }

    protected Guid UserId => ClientInfo.Account.UserId();

    [Slot]
    [NotFoundWhenEmpty]
    [UpdateOn(When.PageLoad), UpdateOn<Library>, UpdateOn<VideoLike>, UpdateOn<WatchList>]
    [Words(TitleActions.FavoriteTitle, TitleActions.WatchListTitle)]
    public async Task<NMInfoHead?> Head(string id)
    {
        TitleCardRow? title = await infoPageProvider.Title(
            UserId,
            Kind,
            NumberOf(id),
            ClientInfo.Language,
            Aborted
        );
        if (title is null)
            return null;

        TitleHeadFacts? facts = await infoPageProvider.Facts(
            UserId,
            Kind,
            title.Id,
            ClientInfo.Country,
            Aborted
        );
        if (facts is null)
            return null;

        bool liked = await infoPageProvider.IsLiked(UserId, Kind, title.Id, Aborted);
        bool onWatchList = await infoPageProvider.OnWatchList(UserId, Kind, title.Id, Aborted);

        return TitleView.ToInfoHead(PageCard.Of(title), facts, liked, onWatchList);
    }

    [Slot]
    [UpdateOn(When.PageLoad)]
    [Words(CastTitle)]
    public async Task<NMCarousel?> Cast(string id)
    {
        List<PersonRow> people = await infoPageProvider.Cast(UserId, Kind, NumberOf(id), Aborted);

        return TitleHead.Cast(people);
    }

    [Slot]
    [UpdateOn(When.PageLoad)]
    [Words(CrewTitle)]
    public async Task<NMCarousel?> Crew(string id)
    {
        List<PersonRow> people = await infoPageProvider.Crew(UserId, Kind, NumberOf(id), Aborted);

        return TitleHead.Crew(people);
    }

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
    public async Task<NMCarousel?> Seasons(string id)
    {
        int showId = NumberOf(id);
        List<SeasonRow> seasons = await infoPageProvider.Seasons(UserId, Kind, showId, Aborted);

        return CardRows.Of(SeasonsTitle, seasons.Select(season => PageCard.Of(season, showId)));
    }

    private async Task<NMCarousel?> Related(string rowTitle, RelatedKind related, string id)
    {
        List<TitleCardRow> titles = await infoPageProvider.Related(
            UserId,
            related,
            Kind,
            NumberOf(id),
            ClientInfo.Language,
            Aborted
        );

        return CardRows.Of(rowTitle, titles.Select(PageCard.Of));
    }

    private static int NumberOf(string id) => RouteId.Number(id);
}
