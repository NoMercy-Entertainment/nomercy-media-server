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
using NoMercy.Api.Components;
using NoMercy.Api.DTOs.Media;
using NoMercy.Api.DTOs.Media.Components;
using NoMercy.Events.Library;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Extensions;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Database.Queries.Paging;
using NoMercy.Database.Queries.Titles;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;

namespace NoMercy.Api.Controllers.V1.Media;

/// <summary>
/// One library as a Rune page, beside today's GET /libraries/{libraryId}, which the Play app
/// keeps reading. A phone, a tablet and a desktop get the grid; a TV and a cast screen the rows by letter.
/// </summary>
[Tags("Media Libraries")]
[Page("pages/libraries/{libraryId}")]
public class LibraryPageController(
    LibraryQueries libraries,
    LibraryScanProgressTracker scanProgress
) : MediaPage
{
    private Task<List<TitleCardRow>>? _firstPart;

    private int PartSize => NMGrid.PartSize(ClientInfo.Device.Screen);

    private Task<List<TitleCardRow>> Part(Ulid libraryId, TitleCursor cursor) =>
        libraries.Titles(ClientInfo.Account.UserId(), libraryId, PartSize, cursor, Aborted);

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

        return scanProgress.Snapshot().Scanning
            ? new NMEmptyState()
                .WithTitle("Scanning your libraries")
                .WithMessage("Content will appear as it's found. This usually takes a few minutes.")
                .WithIcon("scanning")
            : new NMEmptyState()
                .WithTitle("This library is empty")
                .WithMessage("Add media to the library folders and it will appear here.")
                .WithIcon("library");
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

        CardData card = new(first);
        return KitCards.Hero(
            new()
            {
                Title = card.Title,
                Overview = card.Overview,
                Backdrop = card.Backdrop,
                Logo = card.Logo,
                ColorPalette = card.ColorPalette,
            }
        );
    }

    // One row per first letter, as a TV asks today with version=lolomo. A letter with no title has no row.
    [Slot]
    [ShowFor(Screen.Tv, Screen.Cast)]
    [UpdateOn<Library>]
    public async Task<IEnumerable<NMCarousel>> Letters(Ulid libraryId)
    {
        List<CardData> cards = [.. (await Titles(libraryId)).Select(row => new CardData(row))];

        List<(string Letter, List<CardData> Cards)> rows =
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
            .WithItems(part.Select(row => KitCards.Card(new(row))))
            .WithMoreAfter(TitleCursor.MarkAfter(part, PartSize));
    }
}
