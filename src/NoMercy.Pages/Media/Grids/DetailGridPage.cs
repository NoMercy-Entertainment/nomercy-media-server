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

using NoMercy.Database.Queries.Titles;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Cards;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;

namespace NoMercy.Pages.Media.Grids;

/// <summary>The title cards of one genre, group, collection or special, read whole and cut into parts.</summary>
public abstract class DetailGridPage : OffsetGridPage
{
    protected abstract string GridId { get; }

    protected abstract Task<List<TitleCardRow>> All(string id);

    [Slot]
    [UpdateOn<Library>]
    public virtual Task<NMGrid?> Grid(string id, string? after = null) =>
        GridOf(GridId, after, Rows(id), row => KitCards.Card(PageCard.Of(row)));

    [Slot]
    [UpdateOn<Library>]
    [Words(NothingTitle, NothingMessage)]
    public virtual Task<NMEmptyState?> NothingToShow(string id) => NothingOf(Rows(id));

    // An id that is no number names nothing, as 0 does.
    protected static int NumberOf(string id) =>
        int.TryParse(id, out int number) switch
        {
            true => number,
            false => 0,
        };

    private RowPart<TitleCardRow> Rows(string id) => InMemory(() => All(id));
}
