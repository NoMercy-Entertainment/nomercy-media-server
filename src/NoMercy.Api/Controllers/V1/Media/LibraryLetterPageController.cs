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
using NoMercy.Api.Services;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Extensions;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;

namespace NoMercy.Api.Controllers.V1.Media;

/// <summary>
/// The titles of one letter of a library as a Rune page, beside today's
/// GET /libraries/{libraryId}/letter/{letter}, which the Play app keeps reading.
/// </summary>
[Tags("Media Libraries")]
[Page("pages/libraries/{libraryId}/letter/{letter}")]
public class LibraryLetterPageController(LibraryPagesService pages) : MediaPage
{
    // The grid of today's letter route. The letter is its title: data, so it is not translated.
    [Slot]
    [UpdateOn<Library>]
    public async Task<NMGrid?> Grid(Ulid libraryId, string letter, string? after = null)
    {
        int skip = LibraryPageController.SkipOf(after);
        LibraryLetterTitles titles = await pages.LetterTitles(libraryId, letter, skip, Aborted);

        return new NMGrid()
            .WithId("titles")
            .WithTitle(letter)
            .WithItems(
                titles
                    .Movies.Select(movie => new CardData(movie))
                    .Concat(titles.Shows.Select(show => new CardData(show)))
                    .OrderBy(card => card.TitleSort)
                    .Select(KitCards.Card)
            )
            .WithMoreAfter(
                LibraryPageController.AfterOf(
                    skip,
                    LibraryPagesService.PartSize,
                    titles.Movies.Count,
                    titles.Shows.Count
                )
            );
    }
}
