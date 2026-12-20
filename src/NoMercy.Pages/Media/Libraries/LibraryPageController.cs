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
using NoMercy.Database.Queries.Libraries;
using NoMercy.Database.Queries.Paging;
using NoMercy.Database.Queries.Titles;
using NoMercy.Events.Library;
using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Extensions;
using NoMercy.Pages.Frame;
using NoMercy.Pages.Media.Cards;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;

namespace NoMercy.Pages.Media.Libraries;

/// <summary>
/// One library as a Rune page, beside today's GET /libraries/{libraryId}, which the Play app
/// keeps reading. A phone, a tablet and a desktop get the grid; a TV and a cast screen the rows by letter.
/// An unknown library answers 200 with an empty state, as the old route does, never a 404.
/// </summary>
[Tags("Media Libraries")]
[Page("pages/libraries/{libraryId}")]
public class LibraryPageController(
    LibraryQueries libraries,
    LibraryScanProgressTracker scanProgress,
    IFrameFacts frame
) : MediaPage
{
    // The pills a phone and a tablet draw above a library today: the library section of the frame.
    [Slot]
    [ShowFor(Screen.Phone, Screen.Tablet)]
    [UpdateOn<Library>]
    [Words("Libraries")]
    public async Task<NMSectionTabs> Tabs(Ulid libraryId)
    {
        FrameFacts facts = await frame.ReadAsync(
            ClientInfo.Account.UserId(),
            ClientInfo.Language,
            Aborted
        );
        List<TabItem> tabs =
        [
            .. AppFrame
                .LibraryEntries(facts)
                .Select(entry => new TabItem
                {
                    Label = entry.Title,
                    Link = entry.Route,
                    Icon = entry.Icon,
                }),
        ];

        return new NMSectionTabs()
            .WithItems(tabs)
            .WithActive($"/libraries/{libraryId}")
            .WithAriaLabel("Libraries");
    }

    // The letter index of today's library: every letter, the ones with no title dim.
    [Slot]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Desktop)]
    [UpdateOn<Library>]
    public async Task<NMLetterIndex> Index(Ulid libraryId)
    {
        List<string> held = await libraries.Letters(libraryId, Aborted);

        return new NMLetterIndex().WithLetters(
            AlphaBucket
                .Buckets.Select(letter => new LetterEntry
                {
                    Letter = letter,
                    Link = $"/libraries/{libraryId}/letter/{LetterRoute(letter)}",
                    Enabled = held.Contains(letter),
                })
                .ToList()
        );
    }

    // Today's routes name the "#" letter "_": a "#" cannot be part of a path.
    private static string LetterRoute(string letter) =>
        letter switch
        {
            "#" => "_",
            _ => letter,
        };

    private Task<List<TitleCardRow>>? _firstPart;

    private int PartSize => NMGrid.PartSize(ClientInfo.Device.Screen);

    private Task<List<TitleCardRow>> Part(Ulid libraryId, TitleCursor cursor) =>
        libraries.Titles(libraryId, PartSize, cursor, Aborted);

    // Every slot of one request reads the same load: the first part of the titles.
    private Task<List<TitleCardRow>> Titles(Ulid libraryId) =>
        _firstPart ??= Part(libraryId, TitleCursor.Start);

    // Words for a library with no title yet; empty when it has titles.
    [Slot]
    [UpdateOn<Library>]
    [Words(
        "Scanning your libraries",
        "Content will appear as it's found. This usually takes a few minutes.",
        "This library is empty",
        "Add media to the library folders and it will appear here."
    )]
    public async Task<NMEmptyState?> NothingToShow(Ulid libraryId)
    {
        if ((await Titles(libraryId)).Count > 0)
            return null;

        return scanProgress.Snapshot().Scanning switch
        {
            true => new NMEmptyState()
                .WithTitle("Scanning your libraries")
                .WithMessage("Content will appear as it's found. This usually takes a few minutes.")
                .WithIcon("scanning"),
            false => new NMEmptyState()
                .WithTitle("This library is empty")
                .WithMessage("Add media to the library folders and it will appear here.")
                .WithIcon("library"),
        };
    }

    // The hero of a TV and a cast screen. It starts on the first title; the kit view follows the focus.
    [Slot]
    [ShowFor(Screen.Tv, Screen.Cast)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    public async Task<NMHero?> Hero(Ulid libraryId)
    {
        TitleCardRow? first = (await Titles(libraryId)).FirstOrDefault();

        if (first is null)
            return null;

        return KitCards.Hero(HeroCard.From(PageCard.From(first)));
    }

    // One row per first letter, as a TV asks today with version=lolomo. A letter with no title has no row.
    [Slot]
    [ShowFor(Screen.Tv, Screen.Cast)]
    [UpdateOn<Library>]
    public async Task<IEnumerable<NMCarousel>> Letters(Ulid libraryId)
    {
        List<PageCard> cards = [.. (await Titles(libraryId)).Select(PageCard.From)];

        List<(string Letter, List<PageCard> Cards)> rows =
        [
            .. AlphaBucket
                .Buckets.Select(letter =>
                    (
                        letter,
                        cards.Where(card => AlphaBucket.Matches(card.TitleSort, letter)).ToList()
                    )
                )
                .Where(row => row.Item2.Count > 0),
        ];

        return rows.Select(row =>
            new NMCarousel()
                .WithId(row.Letter)
                .WithTitle(NoMercy.Rune.Words.Verbatim(row.Letter))
                .WithItems(row.Cards.Select(KitCards.Card))
        );
    }

    // The titles as a grid, as a phone, a tablet and a desktop ask today, one part at a time;
    // the grid asks the next part through the page's own next link.
    [Slot]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Desktop)]
    [UpdateOn<Library>]
    public async Task<NMGrid?> Grid(Ulid libraryId, string? after = null)
    {
        TitleCursor cursor = TitleCursor.FromMark(after);
        Task<List<TitleCardRow>> load = (cursor == TitleCursor.Start) switch
        {
            true => Titles(libraryId),
            false => Part(libraryId, cursor),
        };
        List<TitleCardRow> part = await load;

        if (cursor == TitleCursor.Start && part.Count == 0)
            return null;

        return new NMGrid()
            .WithId("titles")
            .WithItems(part.Select(row => KitCards.Card(PageCard.From(row))))
            .WithMoreAfter(TitleCursor.MarkAfter(part, PartSize));
    }
}
