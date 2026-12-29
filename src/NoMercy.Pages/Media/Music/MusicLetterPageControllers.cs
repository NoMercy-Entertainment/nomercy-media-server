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

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NoMercy.Authorization;
using NoMercy.Database.Queries.Music;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Grids;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;
using Playlist = NoMercy.Database.Models.Music.Playlist;

namespace NoMercy.Pages.Media.Music;

/// <summary>The cards of one music letter, as one grid with the empty state beside it.</summary>
[Authorize(Policy = MediaPermissionKeys.MusicRead)]
public abstract class MusicLetterPage : OffsetGridPage
{
    protected abstract string Kind { get; }

    /// <summary>The words over a TV row, with the letter of the row: "Artists: A".</summary>
    protected abstract Text RowTitle(string letter);

    protected override bool HasTvRows => true;

    // Today's letter pages of music show nothing while they hold nothing; a TV says so in one line.
    protected override bool IsBlankWhenEmpty => !IsRowScreen;

    /// <summary>The cards of the letter; null is every letter.</summary>
    protected abstract Task<List<MusicCardRow>> OfLetter(Guid userId, string? letter);

    protected abstract Task<List<string>> Letters(Guid userId);

    [Slot]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Desktop)]
    [UpdateOn<Library>]
    public async Task<NMLetterIndex> Index(string letter) =>
        LetterIndexes.Of($"/music/{Kind}", await Letters(ClientInfo.Account.UserId()), letter);

    [Slot]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Desktop)]
    [UpdateOn<Library>]
    public Task<NMGrid?> Grid(string letter, string? after = null) =>
        GridOf(Kind, after, Rows(letter), MusicStartPageController.Card, Words.Verbatim(letter));

    [Slot]
    [ShowFor(Screen.Tv, Screen.Cast)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    public async Task<NMHero?> Hero(string letter) =>
        MusicTvRows.HeroOf(Shown(letter), await Whole(Rows(letter)));

    [Slot]
    [ShowFor(Screen.Tv, Screen.Cast)]
    [UpdateOn<Library>]
    [Words("music.artists_under", "music.albums_under")]
    public async Task<IEnumerable<NMCarousel>> LetterRows(string letter) =>
        MusicTvRows.Of(Kind, RowTitle, Shown(letter), await Whole(Rows(letter)));

    [Slot]
    [UpdateOn<Library>]
    [Words(NoContentTitle)]
    public Task<NMEmptyState?> NothingToShow(string letter) => NothingOf(Rows(letter));

    private RowPart<MusicCardRow> Rows(string letter) =>
        InMemory(() => OfLetter(ClientInfo.Account.UserId(), Shown(letter)));

    // A TV opens the whole list at "_", where the other screens list the names without a letter.
    private string? Shown(string letter) =>
        letter switch
        {
            "_" or "all" when IsRowScreen => null,
            _ => letter,
        };
}

/// <summary>The artists under one letter as a Rune page, beside today's GET /music/artists/letter/{letter}.</summary>
[Tags("Music")]
[Page("pages/music/artists/letter/{letter}")]
public class ArtistsLetterPageController(MusicLetterQueries queries) : MusicLetterPage
{
    protected override string Kind => "artists";

    protected override Text RowTitle(string letter) => new("music.artists_under", new { letter });

    protected override Task<List<MusicCardRow>> OfLetter(Guid userId, string? letter) =>
        queries.Artists(userId, letter, Aborted);

    protected override Task<List<string>> Letters(Guid userId) =>
        queries.ArtistLetters(userId, Aborted);
}

/// <summary>The albums under one letter as a Rune page, beside today's GET /music/albums/letter/{letter}.</summary>
[Tags("Music")]
[Page("pages/music/albums/letter/{letter}")]
public class AlbumsLetterPageController(MusicLetterQueries queries) : MusicLetterPage
{
    protected override string Kind => "albums";

    protected override Text RowTitle(string letter) => new("music.albums_under", new { letter });

    protected override Task<List<MusicCardRow>> OfLetter(Guid userId, string? letter) =>
        queries.Albums(userId, letter, Aborted);

    protected override Task<List<string>> Letters(Guid userId) =>
        queries.AlbumLetters(userId, Aborted);
}

/// <summary>The playlists of the user as a Rune page, beside today's GET /music/playlists.</summary>
[Tags("Music")]
[Page("pages/music/playlists")]
[Authorize(Policy = MediaPermissionKeys.MusicRead)]
public class PlaylistsPageController(MusicLetterQueries queries, MusicCardCovers covers)
    : OffsetGridPage
{
    // Today's app says one line on an empty list, on a TV too; the website keeps the empty grid.
    protected override bool IsBlankWhenEmpty => !IsHandScreen && !IsRowScreen;

    protected override NMEmptyState EmptyList() =>
        IsRowScreen switch
        {
            true => TitleOnly(NoContentTitle),
            false => new NMEmptyState().WithTitle(NoContentTitle).WithIcon("library"),
        };

    [Slot]
    [UpdateOn<Playlist>]
    public Task<NMGrid?> Grid(string? after = null) =>
        GridOf("playlists", after, Rows(), MusicGroupCards.CardOf);

    [Slot]
    [UpdateOn<Playlist>]
    [Words(NoContentTitle)]
    public Task<NMEmptyState?> NothingToShow() => NothingOf(Rows());

    private RowPart<MusicCardRow> Rows() =>
        InMemory(async () =>
        {
            Guid userId = ClientInfo.Account.UserId();

            return await covers.FillAsync(
                userId,
                await queries.Playlists(userId, Aborted),
                Aborted
            );
        });
}
