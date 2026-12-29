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
using NoMercy.NmSystem.Extensions;
using NoMercy.Pages.Media.Cards;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;

namespace NoMercy.Pages.Media.Grids;

/// <summary>A whole list of the library: one grid of cards, and on a TV and a cast screen rows under a hero.</summary>
public abstract class RowListPage<T> : OffsetGridPage
{
    protected abstract string GridId { get; }

    protected abstract string AppRoute { get; }

    protected abstract Task<List<T>> Part(int skip, int take);

    protected abstract IComponent? Card(T row);

    protected abstract NMHero HeroOn(T row);

    /// <summary>The letter of the card in the bar beside the page.</summary>
    protected abstract string LetterOf(T row);

    /// <summary>The key of the TV row the card stands in.</summary>
    protected abstract string RowOf(T row);

    /// <summary>The keys of the TV rows, in the order they stand on the page.</summary>
    protected virtual IEnumerable<string> RowKeys(IEnumerable<T> rows) => AlphaBucket.Buckets;

    protected override bool HasTvRows => true;

    protected override async Task<PageLetters?> LettersOn(string? id) =>
        new(AppRoute, (await Whole<T>(Part)).Select(LetterOf));

    [Slot]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Desktop)]
    [UpdateOn<Library>]
    public Task<NMGrid?> Grid(string? after = null) => GridOf(GridId, after, Part, Card);

    [Slot]
    [ShowFor(Screen.Tv, Screen.Cast)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    public async Task<NMHero?> Hero()
    {
        List<T> rows = await Whole<T>(Part);

        return RowKeys(rows)
            .SelectMany(key => rows.Where(row => RowOf(row) == key))
            .Select(HeroOn)
            .FirstOrDefault();
    }

    [Slot]
    [ShowFor(Screen.Tv, Screen.Cast)]
    [UpdateOn<Library>]
    public async Task<IEnumerable<NMCarousel>> CardRows()
    {
        List<T> rows = await Whole<T>(Part);

        return TvRows.Under(RowKeys(rows), rows, RowOf, Card);
    }

    [Slot]
    [UpdateOn<Library>]
    [Words(NothingTitle, NothingMessage, NoTitlesTitle, NoContentTitle)]
    public Task<NMEmptyState?> NothingToShow() => NothingOf<T>(Part);
}
