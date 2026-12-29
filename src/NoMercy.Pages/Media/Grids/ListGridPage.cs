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

using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Cards;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;

namespace NoMercy.Pages.Media.Grids;

/// <summary>A grid of cards made from one ordered list the page reads whole, then cuts into parts.</summary>
public abstract class ListGridPage<T> : OffsetGridPage
{
    protected abstract string GridId { get; }

    protected abstract Task<List<T>> All();

    protected abstract IComponent? Card(T row);

    [Slot]
    [UpdateOn<Library>]
    public virtual Task<NMGrid?> Grid(string? after = null) => GridOf(GridId, after, Rows(), Card);

    [Slot]
    [UpdateOn<Library>]
    [Words(NothingTitle, NothingMessage, NoTitlesTitle)]
    public virtual Task<NMEmptyState?> NothingToShow() => NothingOf(Rows());

    protected async Task<PageLetters> LettersOfRows(string route, Func<T, string> name) =>
        new(route, (await Whole(Rows())).Select(row => LetterIndexes.LetterOf(null, name(row))));

    protected RowPart<T> Rows() => InMemory(All);
}
