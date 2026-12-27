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
using NoMercy.Database.Queries.Overview;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Changes;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;

namespace NoMercy.Pages.Media.Grids;

/// <summary>A grid of overview cards, read part by part from a query that cuts its own parts.</summary>
public abstract class OverviewGridPage(OverviewQueries overview) : OffsetGridPage
{
    protected OverviewQueries Overview => overview;

    protected abstract string GridId { get; }

    protected abstract Task<List<OverviewCardRow>> Part(int skip, int take);

    protected abstract string AppRoute { get; }

    protected override string? TabsRoute => AppRoute;

    protected override string? HandEmptyTitle => NoTitlesTitle;

    protected override bool HasLetterIndex => true;

    protected override async Task<PageLetters?> LettersOn(string? id) =>
        new(
            AppRoute,
            (await Whole<OverviewCardRow>(Part))
                .Select(PageCard.From)
                .Select(card => LetterIndexes.LetterOf(card.TitleSort, card.Title))
        );

    [Slot]
    [UpdateOn<Library>]
    public Task<NMGrid?> Grid(string? after = null) => GridOf(GridId, after, Part, Card);

    [Slot]
    [UpdateOn<Library>]
    [Words(NothingTitle, NothingMessage, NoTitlesTitle)]
    public Task<NMEmptyState?> NothingToShow() => NothingOf<OverviewCardRow>(Part);

    protected static NMCard Card(OverviewCardRow row) => KitCards.Card(PageCard.From(row));
}

/// <summary>The collections as a Rune page, beside today's GET /collection.</summary>
[Tags("Media")]
[Page("pages/collection", Title = "library.base.collections")]
public class CollectionsPageController(OverviewQueries overview) : OverviewGridPage(overview)
{
    protected override string GridId => "collections";

    protected override string AppRoute => "/collection";

    protected override Task<List<OverviewCardRow>> Part(int skip, int take) =>
        Overview.Collections(ClientInfo.Language, skip, take, Aborted);
}

/// <summary>The specials as a Rune page, beside today's GET /specials.</summary>
[Tags("Media")]
[Page("pages/specials", Title = "library.base.specials")]
public class SpecialsPageController(OverviewQueries overview) : OverviewGridPage(overview)
{
    protected override string GridId => "specials";

    protected override string AppRoute => "/specials";

    protected override Task<List<OverviewCardRow>> Part(int skip, int take) =>
        Overview.Specials(skip, take, Aborted);
}

/// <summary>The liked titles as a Rune page, beside today's GET /userData/favorites.</summary>
[Tags("Media")]
[Page("pages/favorites")]
public class FavoritesPageController(OverviewQueries overview) : OffsetGridPage
{
    public const string PageTitle = "library.base.favorites";
    public const string EmptyTitle = "library.base.no_favorites_yet";
    public const string EmptyMessage = "library.base.no_favorites_yet_message";

    private const string Route = "/favorites";

    protected override string? TabsRoute => Route;

    protected override string? HandEmptyTitle => EmptyTitle;

    protected override bool HasLetterIndex => true;

    protected override async Task<PageLetters?> LettersOn(string? id) =>
        new(
            Route,
            (await Whole(Rows())).Select(card =>
                LetterIndexes.LetterOf(card.TitleSort, card.Title)
            )
        );

    // Today's phone writes no title above its favorites.
    [Slot]
    [ShowFor(Screen.Desktop, Screen.Tv, Screen.Cast)]
    [UpdateOn(When.PageLoad)]
    [Words(PageTitle)]
    public NMPageTitle Title() => TitleOf(PageTitle);

    [Slot]
    [UpdateOn<VideoLike>]
    public Task<NMGrid?> Grid(string? after = null) =>
        GridOf("favorites", after, Rows(), card => KitCards.Card(card));

    [Slot]
    [UpdateOn<VideoLike>]
    [Words(EmptyTitle, EmptyMessage)]
    public Task<NMEmptyState?> NothingToShow() => NothingOf(Rows());

    protected override NMEmptyState EmptyList() => EmptyWith(EmptyTitle, EmptyMessage, "heart");

    // Today's endpoint sorts by title and keeps the first card of a link.
    private RowPart<PageCard> Rows() => InMemory(Cards);

    private async Task<List<PageCard>> Cards()
    {
        List<OverviewCardRow> rows = await overview.Favorites(
            ClientInfo.Account.UserId(),
            ClientInfo.Language,
            Aborted
        );

        return
        [
            .. rows.Select(PageCard.From)
                .OrderBy(card => card.Title, StringComparer.OrdinalIgnoreCase)
                .DistinctBy(card => card.Link),
        ];
    }
}
