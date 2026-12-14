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

    [Slot]
    [UpdateOn<Library>]
    public Task<NMGrid?> Grid(string? after = null) => GridOf(GridId, after, Part, Card);

    [Slot]
    [UpdateOn<Library>]
    [Words(NothingTitle, NothingMessage)]
    public Task<NMEmptyState?> NothingToShow() => NothingOf<OverviewCardRow>(Part);

    protected static NMCard Card(OverviewCardRow row) => KitCards.Card(PageCard.Of(row));
}

/// <summary>The collections as a Rune page, beside today's GET /collection.</summary>
[Tags("Media")]
[Page("pages/collection")]
public class CollectionsPageController(OverviewQueries overview) : OverviewGridPage(overview)
{
    protected override string GridId => "collections";

    protected override Task<List<OverviewCardRow>> Part(int skip, int take) =>
        Overview.Collections(ClientInfo.Account.UserId(), ClientInfo.Language, skip, take, Aborted);
}

/// <summary>The specials as a Rune page, beside today's GET /specials.</summary>
[Tags("Media")]
[Page("pages/specials")]
public class SpecialsPageController(OverviewQueries overview) : OverviewGridPage(overview)
{
    protected override string GridId => "specials";

    protected override Task<List<OverviewCardRow>> Part(int skip, int take) =>
        Overview.Specials(skip, take, Aborted);
}

/// <summary>The liked titles as a Rune page, beside today's GET /userData/favorites.</summary>
[Tags("Media")]
[Page("pages/favorites")]
public class FavoritesPageController(OverviewQueries overview) : OffsetGridPage
{
    [Slot]
    [UpdateOn<VideoLike>]
    public Task<NMGrid?> Grid(string? after = null) =>
        GridOf("favorites", after, Rows(), card => KitCards.Card(card));

    [Slot]
    [UpdateOn<VideoLike>]
    [Words(NothingTitle, NothingMessage)]
    public Task<NMEmptyState?> NothingToShow() => NothingOf(Rows());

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
            .. rows
                .Select(PageCard.Of)
                .OrderBy(card => card.Title, StringComparer.OrdinalIgnoreCase)
                .DistinctBy(card => card.Link),
        ];
    }
}
