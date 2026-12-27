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
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Extensions;
using NoMercy.Pages.Frame;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Grids;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;

namespace NoMercy.Pages.Media.Libraries;

/// <summary>
/// The titles of one letter of a library as a Rune page, beside today's
/// GET /libraries/{libraryId}/letter/{letter}, which the Play app keeps reading.
/// </summary>
[Tags("Media Libraries")]
[Page("pages/libraries/{libraryId}/letter/{letter}")]
public class LibraryLetterPageController(LibraryQueries libraries, IFrameFacts frame) : MediaPage
{
    [Slot]
    [ShowFor(Screen.Phone, Screen.Tablet)]
    [UpdateOn<Library>]
    [Words("nav.libraries")]
    public Task<NMSectionTabs> Tabs(Ulid libraryId) =>
        LibraryTabs(frame, $"/libraries/{libraryId}");

    [Slot]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Desktop)]
    [UpdateOn<Library>]
    public async Task<NMLetterIndex> Index(Ulid libraryId, string letter)
    {
        // Today a phone keeps every letter of a letter page live: it is the way to the others.
        IReadOnlyCollection<string> held = IsHandScreen switch
        {
            true => AlphaBucket.Buckets,
            false => await libraries.Letters(libraryId, Aborted),
        };

        return LetterIndexes.Of($"/libraries/{libraryId}", held, letter);
    }

    // The grid of today's letter route. The letter is its title: data, so it is not translated.
    [Slot]
    [UpdateOn<Library>]
    public async Task<NMGrid?> Grid(Ulid libraryId, string letter, string? after = null)
    {
        int partSize = NMGrid.PartSize(ClientInfo.Device.Screen);
        List<TitleCardRow> part = await libraries.LetterTitles(
            libraryId,
            letter,
            ClientInfo.Language,
            partSize,
            TitleCursor.FromMark(after),
            Aborted
        );

        return new NMGrid()
            .WithId("titles")
            .WithTitle(Words.Verbatim(letter))
            .WithItems(part.Select(row => KitCards.Card(PageCard.From(row))))
            .WithMoreAfter(TitleCursor.MarkAfter(part, partSize));
    }
}
