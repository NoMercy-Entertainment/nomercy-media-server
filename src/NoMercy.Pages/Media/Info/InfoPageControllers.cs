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
using NoMercy.Database.Queries.TvShows;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Domain;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Changes;
using NoMercy.Rune;
using NoMercy.Pages.Media.Watch;
using Library = NoMercy.Database.Models.Libraries.Library;
using UserData = NoMercy.Database.Models.Users.UserData;

namespace NoMercy.Pages.Media.Info;

/// <summary>
/// The info page of a movie or show: its head with the like and watch list buttons, then one row per
/// block today's GET /movie/{id} and GET /tv/{id} carry. Nothing shows for a title the user cannot see.
/// </summary>
public abstract class InfoPage(
    TitleInfoQueries info,
    TitleQueries titles,
    TitleHeadQueries heads
) : MediaPage
{
    public const string CastTitle = "Cast";
    public const string CrewTitle = "Crew";
    public const string RecommendationsTitle = "Recommendations";
    public const string SimilarTitle = "Similar";
    public const string SeasonsTitle = "Seasons";

    protected abstract string Kind { get; }

    private Guid UserId => ClientInfo.Account.UserId();

    protected Guid Caller => UserId;

    [Slot]
    [NotFoundWhenEmpty]
    [UpdateOn(When.PageLoad), UpdateOn<Library>, UpdateOn<VideoLike>, UpdateOn<WatchList>]
    [Words(TitleActions.FavoriteTitle, TitleActions.WatchListTitle)]
    public async Task<NMInfoHead?> Head(string id)
    {
        TitleCardRow? row = await info.Card(
            UserId,
            Kind,
            NumberOf(id),
            ClientInfo.Language,
            Aborted
        );
        TitleHeadFacts? facts = row switch
        {
            null => null,
            _ => await heads.Facts(UserId, Kind, row.Id, ClientInfo.Country, Aborted),
        };
        if (row is null || facts is null)
            return null;

        return InfoHeads.Of(
            PageCard.Of(row),
            facts,
            await titles.IsLiked(UserId, Kind, row.Id, Aborted),
            await info.OnWatchList(UserId, Kind, row.Id, Aborted)
        );
    }

    [Slot]
    [UpdateOn(When.PageLoad)]
    [Words(CastTitle)]
    public async Task<NMCarousel?> Cast(string id) =>
        TitleHead.Cast(await info.Cast(UserId, Kind, NumberOf(id), Aborted));

    [Slot]
    [UpdateOn(When.PageLoad)]
    [Words(CrewTitle)]
    public async Task<NMCarousel?> Crew(string id) =>
        TitleHead.Crew(await info.Crew(UserId, Kind, NumberOf(id), Aborted));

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
                await info.Related(
                    UserId,
                    related,
                    Kind,
                    NumberOf(id),
                    ClientInfo.Language,
                    Aborted
                )
            ).Select(PageCard.Of)
        );

    private static int NumberOf(string id) => RouteId.Number(id);
}

/// <summary>A movie as a Rune page, beside today's GET /movie/{id}.</summary>
[Tags("Media")]
[Page("pages/movie/{id}")]
public class MovieInfoPageController(
    TitleInfoQueries info,
    TitleQueries titles,
    TitleHeadQueries heads
) : InfoPage(info, titles, heads)
{
    protected override string Kind => MediaTypes.MovieMediaType;
}

/// <summary>A show as a Rune page, beside today's GET /tv/{id}.</summary>
[Tags("Media")]
[Page("pages/tv/{id}")]
public class TvInfoPageController(
    TitleInfoQueries info,
    TitleQueries titles,
    TitleHeadQueries heads,
    SeasonEpisodeQueries episodes,
    WatchResumeSettings resume
) : InfoPage(info, titles, heads)
{
    public const string EpisodesTitle = "Episodes";

    protected override string Kind => MediaTypes.TvMediaType;

    [Slot]
    [UpdateOn(When.PageLoad), UpdateOn<Library>, UpdateOn<UserData>]
    [Words(EpisodesTitle)]
    public async Task<NMCarousel?> Episodes(string id)
    {
        List<EpisodeRow> rows = await episodes.Episodes(
            Caller,
            RouteId.Number(id),
            null,
            ClientInfo.Language,
            Aborted
        );
        int rollover = resume.RolloverPercent;

        return rows.Count switch
        {
            0 => null,
            _ => new NMCarousel()
                .WithTitle(EpisodesTitle)
                .WithItems(rows.Select(row => EpisodeCards.Of(row, rollover))),
        };
    }
}
