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
using NoMercy.Database.Queries.Music;
using NoMercy.Database.Queries.Titles;
using NoMercy.Kit.Own;
using NoMercy.Pages.Media.Music;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;

namespace NoMercy.Pages.Media.Grids;

/// <summary>
/// The movies, shows, artists, albums and tracks that match a query (the id is the query text), only
/// from libraries the user may see. Today's GET /search/video lets every user find every title; this
/// page does not.
/// </summary>
[Tags("Media")]
[Page("pages/search/{id}", Title = "nav.search")]
public class SearchPageController(TitleSearchQueries search, MusicSearchQueries music)
    : DetailGridPage
{
    protected override string GridId => "search-titles";

    protected override Task<List<TitleCardRow>> All(string id) =>
        search.Titles(id, ClientInfo.Language, Aborted);

    [Slot]
    [UpdateOn<Library>]
    [Words(
        "nav.artists",
        MusicStartPageController.ArtistTracks,
        MusicStartPageController.ArtistTracksOne
    )]
    public async Task<NMCarousel?> Artists(string id) =>
        MusicSearchCards.Row(
            "search-artists",
            "nav.artists",
            await music.Artists(ClientInfo.Account.UserId(), id, Aborted),
            MusicStartPageController.Card
        );

    [Slot]
    [UpdateOn<Library>]
    [Words(
        "nav.albums",
        MusicStartPageController.AlbumTracks,
        MusicStartPageController.AlbumTracksOne
    )]
    public async Task<NMCarousel?> Albums(string id) =>
        MusicSearchCards.Row(
            "search-albums",
            "nav.albums",
            await music.Albums(ClientInfo.Account.UserId(), id, Aborted),
            MusicStartPageController.Card
        );

    [Slot]
    [UpdateOn<Library>]
    [Words("music.tracks")]
    public async Task<NMCarousel?> Tracks(string id) =>
        MusicSearchCards.Row(
            "search-tracks",
            "music.tracks",
            await music.Tracks(ClientInfo.Account.UserId(), id, Aborted),
            MusicSearchCards.Track
        );
}
