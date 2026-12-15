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
using NoMercy.Database.Queries.Overview;
using NoMercy.Database.Queries.Titles;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Changes;
using NoMercy.Pages.Media.Info;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;

namespace NoMercy.Pages.Media.Grids;

/// <summary>The titles of one genre as a Rune page, beside today's GET /genres/{id}.</summary>
[Tags("Media")]
[Page("pages/genres/{id}")]
public class GenrePageController(TitleListQueries lists) : SubjectGridPage
{
    protected override string GridId => "genre-items";

    protected override Task<List<TitleCardRow>> All(string id) =>
        lists.OfGenre(ClientInfo.Account.UserId(), NumberOf(id), ClientInfo.Language, Aborted);
}

/// <summary>The titles of one anime group: the kind and the grid id are all that differ.</summary>
public abstract class AnimeGroupTitlesPage(TitleListQueries lists) : SubjectGridPage
{
    protected abstract AnimeGroupKind Kind { get; }

    protected override Task<List<TitleCardRow>> All(string id) =>
        lists.OfAnimeGroup(
            ClientInfo.Account.UserId(),
            Kind,
            NumberOf(id),
            ClientInfo.Language,
            Aborted
        );
}

/// <summary>One anime theme as a Rune page, beside today's GET /anime/themes/{id}.</summary>
[Tags("Media")]
[Page("pages/anime/themes/{id}")]
public class AnimeThemePageController(TitleListQueries lists) : AnimeGroupTitlesPage(lists)
{
    protected override string GridId => "anime-theme-items";
    protected override AnimeGroupKind Kind => AnimeGroupKind.Theme;
}

/// <summary>One anime demographic as a Rune page, beside today's GET /anime/demographics/{id}.</summary>
[Tags("Media")]
[Page("pages/anime/demographics/{id}")]
public class AnimeDemographicPageController(TitleListQueries lists) : AnimeGroupTitlesPage(lists)
{
    protected override string GridId => "anime-demographic-items";
    protected override AnimeGroupKind Kind => AnimeGroupKind.Demographic;
}

/// <summary>One anime season as a Rune page, beside today's GET /anime/seasons/{id}.</summary>
[Tags("Media")]
[Page("pages/anime/seasons/{id}")]
public class AnimeSeasonPageController(TitleListQueries lists) : AnimeGroupTitlesPage(lists)
{
    protected override string GridId => "anime-season-items";
    protected override AnimeGroupKind Kind => AnimeGroupKind.Season;
}

/// <summary>The movies of one collection as a Rune page, beside the parts row of GET /collection/{id}.</summary>
[Tags("Media")]
[Page("pages/collection/{id}")]
public class CollectionPageController(TitleListQueries lists, CollectionInfoQueries info)
    : DetailGridPage
{
    protected override string GridId => "collection-parts";

    private Guid UserId => ClientInfo.Account.UserId();

    protected override Task<List<TitleCardRow>> All(string id) =>
        lists.OfCollection(UserId, NumberOf(id), ClientInfo.Language, Aborted);

    [Slot]
    [NotFoundWhenEmpty]
    [UpdateOn(When.PageLoad)]
    [UpdateOn<WatchList>]
    [UpdateOn<VideoLike>]
    [UpdateOn<Library>]
    [Words(TitleActions.WatchListTitle, TitleActions.FavoriteTitle)]
    public Task<NMHomeCard?> Head(string id) => HeadOf(NumberOf(id));

    private async Task<NMHomeCard?> HeadOf(int collection)
    {
        OverviewCardRow? row = await info.Card(UserId, collection, ClientInfo.Language, Aborted);
        if (row is null)
            return null;

        (bool liked, bool onList) = await info.Marks(UserId, collection, Aborted);

        return TitleHead.From(PageCard.From(row), liked, onList);
    }

    [Slot]
    [UpdateOn(When.PageLoad)]
    [Words(InfoPageController.CastTitle)]
    public async Task<NMCarousel?> Cast(string id) =>
        TitleHead.Cast(await info.Cast(UserId, NumberOf(id), Aborted));

    [Slot]
    [UpdateOn(When.PageLoad)]
    [Words(InfoPageController.CrewTitle)]
    public async Task<NMCarousel?> Crew(string id) =>
        TitleHead.Crew(await info.Crew(UserId, NumberOf(id), Aborted));
}

/// <summary>The titles of one special as a Rune page, beside today's GET /specials/{id}.</summary>
[Tags("Media")]
[Page("pages/specials/{id}")]
public class SpecialPageController(TitleListQueries lists, OverviewQueries info) : DetailGridPage
{
    protected override string GridId => "special-items";

    [Slot]
    [NotFoundWhenEmpty]
    [UpdateOn<Library>]
    public Task<NMHomeCard?> Head(string id) => HeadOf(id);

    private async Task<NMHomeCard?> HeadOf(string id)
    {
        if (!Ulid.TryParse(id, out Ulid special))
            return null;

        OverviewCardRow? row = await info.SpecialCard(special, Aborted);

        return row switch
        {
            null => null,
            _ => KitCards.HomeCard(HeroCard.From(PageCard.From(row))),
        };
    }

    protected override Task<List<TitleCardRow>> All(string id) =>
        Ulid.TryParse(id, out Ulid special) switch
        {
            true => lists.OfSpecial(special, ClientInfo.Language, Aborted),
            false => Task.FromResult(new List<TitleCardRow>()),
        };
}
