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

using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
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
[ApiVersion(1.0)]
[Tags("Media Libraries")]
[Authorize]
[Authorize(Policy = "MediaAccess")]
[Page("pages/libraries/{libraryId}/letter/{letter}")]
public class LibraryLetterPageController(LibraryPagesService pages) : PageController
{
    // The size of one part: the page size of today's route.
    private static readonly int Take = new PageRequestDto().Take;

    [HttpGet]
    public Task<PageAnswer> Index(Ulid libraryId, string letter, string? after = null) =>
        Page(Grid);

    // The grid of today's letter route. The letter is its title: data, so it is not translated.
    [Slot]
    [ApiExplorerSettings(IgnoreApi = true)]
    [UpdateOn<Library>]
    public async Task<NMGrid?> Grid(Ulid libraryId, string letter, string? after = null)
    {
        int skip = LibraryPageController.SkipOf(after);
        LibraryLetterTitles titles = await pages.LoadLetterTitlesAsync(
            ClientInfo.Account.Id,
            libraryId,
            letter,
            ClientInfo.Language,
            ClientInfo.Country,
            Take,
            skip / Take,
            HttpContext.RequestAborted
        );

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
                    Take,
                    titles.Movies.Count,
                    titles.Shows.Count
                )
            );
    }
}
