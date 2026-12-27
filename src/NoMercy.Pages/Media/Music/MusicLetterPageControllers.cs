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

    // Today's letter pages of music show nothing while they hold nothing.
    protected override bool IsBlankWhenEmpty => true;

    protected abstract Task<List<MusicCardRow>> OfLetter(Guid userId, string letter);

    protected abstract Task<List<string>> Letters(Guid userId);

    [Slot]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Desktop)]
    [UpdateOn<Library>]
    public async Task<NMLetterIndex> Index(string letter) =>
        LetterIndexes.Of($"/music/{Kind}", await Letters(ClientInfo.Account.UserId()), letter);

    [Slot]
    [UpdateOn<Library>]
    public Task<NMGrid?> Grid(string letter, string? after = null) =>
        GridOf(Kind, after, Rows(letter), MusicStartPageController.Card, Words.Verbatim(letter));

    [Slot]
    [UpdateOn<Library>]
    [Words(NothingTitle, NothingMessage)]
    public Task<NMEmptyState?> NothingToShow(string letter) => NothingOf(Rows(letter));

    private RowPart<MusicCardRow> Rows(string letter) =>
        InMemory(() => OfLetter(ClientInfo.Account.UserId(), letter));
}

/// <summary>The artists under one letter as a Rune page, beside today's GET /music/artists/letter/{letter}.</summary>
[Tags("Music")]
[Page("pages/music/artists/letter/{letter}")]
public class ArtistsLetterPageController(MusicLetterQueries queries) : MusicLetterPage
{
    protected override string Kind => "artists";

    protected override Task<List<MusicCardRow>> OfLetter(Guid userId, string letter) =>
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

    protected override Task<List<MusicCardRow>> OfLetter(Guid userId, string letter) =>
        queries.Albums(userId, letter, Aborted);

    protected override Task<List<string>> Letters(Guid userId) =>
        queries.AlbumLetters(userId, Aborted);
}

/// <summary>The playlists of the user as a Rune page, beside today's GET /music/playlists.</summary>
[Tags("Music")]
[Page("pages/music/playlists")]
[Authorize(Policy = MediaPermissionKeys.MusicRead)]
public class PlaylistsPageController(MusicLetterQueries queries) : OffsetGridPage
{
    public const string NoContentTitle = "music.no_content";

    private bool OnHandheld => MusicListActions.IsHandheld(ClientInfo.Device.Screen);

    // Today's app says one line on an empty list; the other screens keep the empty grid.
    protected override bool IsBlankWhenEmpty => !OnHandheld;

    protected override NMEmptyState EmptyList() =>
        new NMEmptyState().WithTitle(NoContentTitle).WithIcon("library");

    [Slot]
    [UpdateOn<Playlist>]
    public Task<NMGrid?> Grid(string? after = null) =>
        GridOf("playlists", after, Rows(), MusicStartPageController.Card);

    [Slot]
    [UpdateOn<Playlist>]
    [Words(NoContentTitle)]
    public Task<NMEmptyState?> NothingToShow() => NothingOf(Rows());

    private RowPart<MusicCardRow> Rows() =>
        InMemory(() => queries.Playlists(ClientInfo.Account.UserId(), Aborted));
}
