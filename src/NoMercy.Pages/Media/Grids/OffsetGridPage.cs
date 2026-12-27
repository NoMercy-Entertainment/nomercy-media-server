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

using Microsoft.Extensions.DependencyInjection;
using NoMercy.Database.Queries.Paging;
using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.Pages.Frame;
using NoMercy.Pages.Media.Cards;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;

namespace NoMercy.Pages.Media.Grids;

/// <summary>The route of a page with a letter index and the letter of each of its cards.</summary>
public sealed record PageLetters(string Route, IEnumerable<string> Letters);

/// <summary>Loads the rows from <c>skip</c> on, at most <c>take</c> of them.</summary>
public delegate Task<List<T>> RowPart<T>(int skip, int take);

/// <summary>
/// A page that is one grid of cards, read part by part from an ordered list that has no title key.
/// A part starts after the rows an opaque mark names; the grid asks the next part through the page.
/// </summary>
public abstract class OffsetGridPage : MediaPage
{
    public const string NothingTitle = "library.base.nothing_yet";
    public const string NothingMessage = "library.base.nothing_yet_message";

    public const string NoTitlesTitle = "library.base.no_titles_yet";

    private object? _first;

    /// <summary>The link of the pill that is open above this page on a phone; null draws no pills.</summary>
    protected virtual string? TabsRoute => null;

    /// <summary>The one line a phone and a tablet write while the page holds nothing.</summary>
    protected virtual string? HandEmptyTitle => null;

    protected virtual bool HasLetterIndex => false;

    /// <summary>The app route of the page and the letter of every card on it.</summary>
    protected virtual Task<PageLetters?> LettersOn(string? id) =>
        Task.FromResult<PageLetters?>(null);

    // A letter can only be jumped to when its card is on the page, so an indexed page comes whole.
    protected virtual int PartSize =>
        (HasLetterIndex, IsHandScreen) switch
        {
            (true, true) => int.MaxValue,
            _ => NMGrid.PartSize(ClientInfo.Device.Screen),
        };

    [Slot]
    [ShowFor(Screen.Phone, Screen.Tablet)]
    [UpdateOn<Library>]
    [Words("nav.libraries")]
    public async Task<NMSectionTabs?> SectionPills() =>
        TabsRoute switch
        {
            { } route => await LibraryTabs(
                HttpContext.RequestServices.GetRequiredService<IFrameFacts>(),
                route
            ),
            null => null,
        };

    [Slot]
    [ShowFor(Screen.Phone, Screen.Tablet)]
    [UpdateOn<Library>]
    public async Task<NMLetterIndex?> LetterBar(string? id = null)
    {
        if (await LettersOn(id) is not { } page)
            return null;

        List<string> held = [.. page.Letters.Distinct()];

        return LetterIndexes.IsShort(held) switch
        {
            true => null,
            false => LetterIndexes.OnPage(page.Route, held),
        };
    }

    // The whole list of a page with a letter index; the grid reads the same load.
    protected Task<List<T>> Whole<T>(RowPart<T> load) => Part(null, load);

    // Every slot of one request reads the same first part.
    private Task<List<T>> Part<T>(string? after, RowPart<T> load)
    {
        int offset = PageOffset.FromMark(after);

        return offset switch
        {
            0 => (Task<List<T>>)(_first ??= load(0, PartSize)),
            _ => load(offset, PartSize),
        };
    }

    // A list the page holds whole in memory, cut into parts.
    protected static RowPart<T> InMemory<T>(Func<Task<List<T>>> all) =>
        async (skip, take) => PageOffset.Slice(await all(), skip, take);

    protected async Task<NMGrid?> GridOf<T>(
        string id,
        string? after,
        RowPart<T> load,
        Func<T, IComponent?> card,
        Text? title = null
    )
    {
        List<T> part = await Part(after, load);
        int offset = PageOffset.FromMark(after);

        bool isEmpty = offset == 0 && part.Count == 0;

        if (isEmpty && !IsBlankWhenEmpty)
            return null;

        NMGrid grid = new NMGrid()
            .WithId(id)
            .WithItems(part.Select(card))
            .WithMoreAfter(PageOffset.MarkAfter(offset, part.Count, PartSize));

        return title switch
        {
            { } text when !isEmpty => grid.WithTitle(text),
            _ => grid,
        };
    }

    // An empty grid draws nothing, and it keeps a page with an id from reading as not found.
    protected virtual bool IsBlankWhenEmpty => false;

    protected async Task<NMEmptyState?> NothingOf<T>(RowPart<T> load) =>
        (await Part(null, load)).Count switch
        {
            0 when !IsBlankWhenEmpty => (HandEmptyTitle, IsHandScreen) switch
            {
                ({ } title, true) => TitleOnly(title),
                _ => EmptyList(),
            },
            _ => null,
        };

    /// <summary>What the page shows while its list holds nothing.</summary>
    protected virtual NMEmptyState EmptyList() => NothingYet();

    /// <summary>The empty state of a list that holds nothing yet.</summary>
    public static NMEmptyState NothingYet() => EmptyWith(NothingTitle, NothingMessage, "library");

    /// <summary>An empty state with words and an icon of its own.</summary>
    protected static NMEmptyState EmptyWith(Text title, Text message, string icon) =>
        new NMEmptyState().WithTitle(title).WithMessage(message).WithIcon(icon);
}
