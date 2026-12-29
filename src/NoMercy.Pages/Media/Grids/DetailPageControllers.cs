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
using NoMercy.Database.Queries.Titles;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Cards;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;

namespace NoMercy.Pages.Media.Grids;

/// <summary>The titles of one genre as a Rune page, beside today's GET /genres/{id}.</summary>
[Tags("Media")]
[Page("pages/genres/{id}", Title = "common.genre")]
public class GenrePageController(TitleListQueries lists) : SubjectGridPage
{
    protected override string GridId => "genre-items";

    protected override HandList Hand => HandList.OfTitles("/genres");

    protected override async Task<PageLetters?> LettersOn(string? id) =>
        await LettersOfTitles($"/genres/{id}", id ?? string.Empty);

    protected override Task<List<TitleCardRow>> All(string id) =>
        lists.OfGenre(NumberOf(id), ClientInfo.Language, Aborted);
}

/// <summary>The titles of one anime group: the kind and the grid id are all that differ.</summary>
public abstract class AnimeGroupTitlesPage(TitleListQueries lists, AnimeGroupQueries groups)
    : SubjectGridPage
{
    // One group is a short list: it is one row that carries the name of the group.
    [Slot]
    [ShowFor(Screen.Tv, Screen.Cast)]
    [UpdateOn<Library>]
    [Words(KitCards.Winter, KitCards.Spring, KitCards.Summer, KitCards.Fall)]
    public override async Task<IEnumerable<NMCarousel>> TitleRows(string id)
    {
        AnimeGroupRow? group = await groups.Named(NumberOf(id), Kind, ClientInfo.Language, Aborted);

        if (group is null)
            return [];

        Text name = KitCards.GroupTitle(PageGroup.From(group));

        return [TvRows.Row(GridId, name, (await Cards(id)).Select(KitCards.Card))];
    }

    protected abstract AnimeGroupKind Kind { get; }

    protected abstract string ListRoute { get; }

    protected override HandList Hand => HandList.OfTitles(ListRoute);

    protected override async Task<PageLetters?> LettersOn(string? id) =>
        await LettersOfTitles($"{ListRoute}/{id}", id ?? string.Empty);

    protected override Task<List<TitleCardRow>> All(string id) =>
        lists.OfAnimeGroup(Kind, NumberOf(id), ClientInfo.Language, Aborted);
}

/// <summary>One anime theme as a Rune page, beside today's GET /anime/themes/{id}.</summary>
[Tags("Media")]
[Page("pages/anime/themes/{id}")]
public class AnimeThemePageController(TitleListQueries lists, AnimeGroupQueries groups)
    : AnimeGroupTitlesPage(lists, groups)
{
    protected override string GridId => "anime-theme-items";
    protected override AnimeGroupKind Kind => AnimeGroupKind.Theme;
    protected override string ListRoute => "/anime/themes";
}

/// <summary>One anime demographic as a Rune page, beside today's GET /anime/demographics/{id}.</summary>
[Tags("Media")]
[Page("pages/anime/demographics/{id}")]
public class AnimeDemographicPageController(TitleListQueries lists, AnimeGroupQueries groups)
    : AnimeGroupTitlesPage(lists, groups)
{
    protected override string GridId => "anime-demographic-items";
    protected override AnimeGroupKind Kind => AnimeGroupKind.Demographic;
    protected override string ListRoute => "/anime/demographics";
}

/// <summary>One anime season as a Rune page, beside today's GET /anime/seasons/{id}.</summary>
[Tags("Media")]
[Page("pages/anime/seasons/{id}")]
public class AnimeSeasonPageController(TitleListQueries lists, AnimeGroupQueries groups)
    : AnimeGroupTitlesPage(lists, groups)
{
    protected override string GridId => "anime-season-items";
    protected override AnimeGroupKind Kind => AnimeGroupKind.Season;
    protected override string ListRoute => "/anime/seasons";
}

/// <summary>The movies of one collection as a Rune page, beside the parts row of GET /collection/{id}.</summary>
[Tags("Media")]
[Page("pages/collection/{id}")]
public class CollectionPageController(TitleListQueries lists, CollectionInfoQueries info)
    : TitleSetPage(info)
{
    protected override string GridId => "collection-parts";
    protected override string ManagePermission => MediaPermissionKeys.CollectionsManage;

    protected override UiAction[] ManagerItems(string id, Uri link) =>
        TitleSetActions.OfCollection(id, link);

    protected override Task<List<TitleCardRow>> All(string id) =>
        lists.OfCollection(NumberOf(id), ClientInfo.Language, Aborted);
}

/// <summary>The titles of one special as a Rune page, beside today's GET /specials/{id}.</summary>
[Tags("Media")]
[Page("pages/specials/{id}")]
public class SpecialPageController(TitleListQueries lists, SpecialInfoQueries info)
    : TitleSetPage(info)
{
    protected override string GridId => "special-items";
    protected override string ManagePermission => MediaPermissionKeys.SpecialsManage;

    protected override UiAction[] ManagerItems(string id, Uri link) =>
        TitleSetActions.OfSpecial(id, link);

    protected override Task<List<TitleCardRow>> All(string id) =>
        Ulid.TryParse(id, out Ulid special) switch
        {
            true => lists.OfSpecial(special, ClientInfo.Language, Aborted),
            false => Task.FromResult(new List<TitleCardRow>()),
        };
}
