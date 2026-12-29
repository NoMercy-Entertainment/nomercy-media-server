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

/// <summary>The title cards of one collection, special, list or search: an empty grid is still a page.</summary>
public abstract class DetailGridPage : DetailGridParts
{
    [Slot]
    [UpdateOn<Library>]
    public virtual Task<NMGrid?> Grid(string id, string? after = null) => GridFor(id, after);
}

/// <summary>A page whose titles are the subject (a genre, an anime group): without a title it is 404.</summary>
public abstract class SubjectGridPage : DetailGridParts
{
    protected override bool HasTvRows => true;

    [Slot]
    [NotFoundWhenEmpty]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Desktop)]
    [UpdateOn<Library>]
    public virtual Task<NMGrid?> Grid(string id, string? after = null) => GridFor(id, after);

    [Slot]
    [NotFoundWhenEmpty]
    [ShowFor(Screen.Tv, Screen.Cast)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    public async Task<NMHero?> Hero(string id) => TvRows.HeroOf(await Cards(id));

    [Slot]
    [ShowFor(Screen.Tv, Screen.Cast)]
    [UpdateOn<Library>]
    public virtual async Task<IEnumerable<NMCarousel>> TitleRows(string id) =>
        TvRows.ByLetter(await Cards(id));
}

/// <summary>Rows and empty state. Keep it below the two bases: Rune orders slots by declaration.</summary>
public abstract class DetailGridParts : OffsetGridPage
{
    protected abstract string GridId { get; }

    protected abstract Task<List<TitleCardRow>> All(string id);

    [Slot]
    [UpdateOn<Library>]
    [Words(NothingTitle, NothingMessage, NoTitlesTitle, NoContentTitle)]
    public virtual Task<NMEmptyState?> NothingToShow(string id) => NothingOf(Rows(id));

    /// <summary>False on a screen that shows the titles some other way.</summary>
    protected virtual bool DrawsGrid => true;

    protected Task<NMGrid?> GridFor(string id, string? after) =>
        DrawsGrid switch
        {
            true => GridOf(GridId, after, Rows(id), row => KitCards.Card(PageCard.From(row))),
            false => Task.FromResult<NMGrid?>(null),
        };

    // An id that is no number names nothing, as 0 does.
    protected static int NumberOf(string id) =>
        int.TryParse(id, out int number) switch
        {
            true => number,
            false => 0,
        };

    protected async Task<PageLetters> LettersOfTitles(string route, string id) =>
        new(
            route,
            (await Cards(id)).Select(card => LetterIndexes.LetterOf(card.TitleSort, card.Title))
        );

    protected async Task<IEnumerable<PageCard>> Cards(string id) =>
        (await Whole(Rows(id))).Select(PageCard.From);

    private RowPart<TitleCardRow> Rows(string id) => InMemory(() => All(id));
}
