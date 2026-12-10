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
using NoMercy.Events.Library;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Extensions;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;

namespace NoMercy.Api.Controllers.V1.Media;

/// <summary>
/// One library as a Rune page, beside today's GET /libraries/{libraryId}, which the Play app
/// keeps reading. A phone, a tablet and a desktop get the grid; a TV and a cast screen the rows by letter.
/// </summary>
[ApiVersion(1.0)]
[Tags("Media Libraries")]
[Authorize]
[Authorize(Policy = "MediaAccess")]
[Page("pages/libraries/{libraryId}")]
public class LibraryPageController(
    LibraryPagesService pages,
    LibraryScanProgressTracker scanProgress
) : PageController
{
    private Task<LibraryTitles>? _titles;

    // Every slot of one request reads the same load: the first page of today's route.
    private Task<LibraryTitles> Titles(Ulid libraryId) => _titles ??= TitlesFrom(libraryId, 0);

    // One part of today's route: Take movies and Take shows from <paramref name="skip"/>.
    private Task<LibraryTitles> TitlesFrom(Ulid libraryId, int skip) =>
        pages.LoadTitlesAsync(
            ClientInfo.Account.Id,
            libraryId,
            ClientInfo.Country,
            Take,
            skip,
            HttpContext.RequestAborted
        );

    // The size of one part: the page size of today's route.
    private static readonly int Take = new PageRequestDto().Take;

    /// <summary>Where the part after <paramref name="after"/> starts. No mark, or a bad one, is the start.</summary>
    internal static int SkipOf(string? after) =>
        int.TryParse(after, out int skip) && skip > 0 ? skip : 0;

    /// <summary>The mark of the part after this one; null when neither list filled its part.</summary>
    internal static string? AfterOf(int skip, int take, int movies, int shows) =>
        movies >= take || shows >= take ? (skip + take).ToString() : null;

    // Every key this page sends as a Text. A title and a letter are data and are not in the list.
    internal static readonly string[] Words =
    [
        "Scanning your libraries",
        "Content will appear as it's found. This usually takes a few minutes.",
        "This library is empty",
        "Add media to the library folders and it will appear here.",
    ];

    [HttpGet("translations")]
    public Translations Translations() => KitCards.Translations(ClientInfo.Language, Words);

    [HttpGet]
    public Task<PageAnswer> Index(Ulid libraryId, string? after = null) =>
        Page(NothingToShow, Hero, Letters, Grid);

    // The titles as a grid, as a phone, a tablet and a desktop ask today. One part is one page of
    // today's route; the grid asks the next part through the page's own next link.
    [Slot]
    [ApiExplorerSettings(IgnoreApi = true)]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Desktop)]
    [UpdateOn<Library>]
    public async Task<NMGrid?> Grid(Ulid libraryId, string? after = null)
    {
        int skip = SkipOf(after);
        LibraryTitles titles = skip == 0 ? await Titles(libraryId) : await TitlesFrom(libraryId, skip);

        if (skip == 0 && titles.IsEmpty)
            return null;

        return new NMGrid()
            .WithId("titles")
            .WithItems(
                titles
                    .Movies.Select(movie => new CardData(movie))
                    .Concat(titles.Shows.Select(show => new CardData(show)))
                    .OrderBy(card => card.TitleSort)
                    .Select(KitCards.Card)
            )
            .WithMoreAfter(AfterOf(skip, Take, titles.Movies.Count, titles.Shows.Count));
    }

    // The hero of a TV and a cast screen. It starts on the first title; the kit view follows the focus.
    [Slot]
    [ApiExplorerSettings(IgnoreApi = true)]
    [ShowFor(Screen.Tv, Screen.Cast)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    public async Task<NMHero?> Hero(Ulid libraryId)
    {
        LibraryTitles titles = await Titles(libraryId);
        NmCardDto? first = titles
            .Movies.Select(movie => (movie.TitleSort, Card: new NmCardDto(movie)))
            .Concat(titles.Shows.Select(show => (show.TitleSort, Card: new NmCardDto(show))))
            .OrderBy(title => title.TitleSort)
            .Select(title => title.Card)
            .FirstOrDefault();

        return first is null ? null : KitCards.Hero(new(first));
    }

    // Words for a library with no title yet; empty when it has titles.
    [Slot]
    [ApiExplorerSettings(IgnoreApi = true)]
    [UpdateOn<Library>]
    public async Task<NMEmptyState?> NothingToShow(Ulid libraryId)
    {
        if (!(await Titles(libraryId)).IsEmpty)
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

    // One row per first letter, as a TV asks today with version=lolomo. A letter with no title has no row.
    [Slot]
    [ApiExplorerSettings(IgnoreApi = true)]
    [ShowFor(Screen.Tv, Screen.Cast)]
    [UpdateOn<Library>]
    public async Task<IEnumerable<NMCarousel>> Letters(Ulid libraryId)
    {
        LibraryTitles titles = await Titles(libraryId);
        List<CardData> cards =
        [
            .. titles.Movies.Select(movie => new CardData(movie)),
            .. titles.Shows.Select(show => new CardData(show)),
        ];

        List<(string Letter, List<CardData> Cards)> rows =
        [
            .. AlphaBucket
                .Buckets.Select(letter =>
                    (
                        letter,
                        cards
                            .Where(card => AlphaBucket.Matches(card.TitleSort, letter))
                            .OrderBy(card => card.TitleSort)
                            .ToList()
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
}
