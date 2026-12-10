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

using Microsoft.AspNetCore.Mvc;
using NoMercy.Api.Components;
using NoMercy.Api.Controllers.V1.Media;
using NoMercy.Database.Queries.Music;
using NoMercy.Kit.Own;
using NoMercy.Rune;
using Library = NoMercy.Database.Models.Libraries.Library;
using Playlist = NoMercy.Database.Models.Music.Playlist;

namespace NoMercy.Api.Controllers.V1.Music;

/// <summary>
/// The music start page as a Rune page, beside today's GET /music/start, which old clients keep reading.
/// Same parts, ids, titles and more links; the cards of a row are shuffled per load, as today.
/// </summary>
[Tags("Music")]
[Page("pages/music", Title = "Music")]
public class MusicStartPageController(MusicQueries queries, Random shuffle) : MediaPage
{
    // The most listened artist, album and playlist. A like or a play moves them.
    [Slot]
    [UpdateOn(When.PageLoad), UpdateOn<MusicLike>]
    [Words("Most listened artist", "Most listened album", "Most listened playlist")]
    public async Task<NMContainer> TopItems()
    {
        Guid userId = ClientInfo.Account.Id;
        MusicCardRow? artist = await queries.TopArtist(userId, Aborted);
        MusicCardRow? album = await queries.TopAlbum(userId, Aborted);
        MusicCardRow? playlist = await queries.TopPlaylist(userId, Aborted);

        return new NMContainer()
            .WithId("top-items")
            .WithItems(
            [
                Top(artist, "favorite-artist", "Most listened artist"),
                Top(album, "favorite-album", "Most listened album"),
                Top(playlist, "favorite-playlist", "Most listened playlist"),
            ]);
    }

    [Slot]
    [UpdateOn<MusicLike>]
    [Words("Favorite Artists")]
    public async Task<NMCarousel> FavoriteArtists() =>
        Row("favorite-artists", "Favorite Artists", null,
            await queries.FavoriteArtists(ClientInfo.Account.Id, RowSize, Aborted));

    [Slot]
    [UpdateOn<MusicLike>]
    [Words("Favorite Albums")]
    public async Task<NMCarousel> FavoriteAlbums() =>
        Row("favorite-albums", "Favorite Albums", null,
            await queries.FavoriteAlbums(ClientInfo.Account.Id, RowSize, Aborted));

    [Slot]
    [UpdateOn<Playlist>]
    [Words("Playlists")]
    public async Task<NMCarousel> Playlists() =>
        Row("playlists", "Playlists", "/music/playlists",
            await queries.Playlists(ClientInfo.Account.Id, RowSize, Aborted));

    [Slot]
    [UpdateOn<Library>]
    [Words("Artists")]
    public async Task<NMCarousel> Artists() =>
        Row("artists", "Artists", "/music/artists/letter/_", await queries.NewestArtists(RowSize, Aborted));

    [Slot]
    [UpdateOn<Library>]
    [Words("Albums")]
    public async Task<NMCarousel> Albums() =>
        Row("albums", "Albums", "/music/albums/letter/_", await queries.NewestAlbums(RowSize, Aborted));

    [Slot]
    [UpdateOn<Library>]
    [Words("Genres")]
    public async Task<NMCarousel> Genres() =>
        Row("genres", "Genres", "/music/genres/letter/_", await queries.BiggestGenres(RowSize, Aborted));

    private int RowSize => NMCarousel.MostItems(ClientInfo.Device.Screen);

    private NMCarousel Row(string id, string title, string? moreLink, List<MusicCardRow> cards)
    {
        NMCarousel row = new NMCarousel()
            .WithId(id)
            .WithTitle(new Text(title))
            .WithItems(cards.OrderBy(_ => shuffle.Next()).Select(Card));

        if (moreLink is not null)
            row = row.WithMoreLink(moreLink);

        return row;
    }

    private static NMMusicCard? Top(MusicCardRow? row, string id, string title)
    {
        if (row is null)
            return null;

        return Card(row).WithId(id).WithSubtitle(new Text(title));
    }

    internal static NMMusicCard Card(MusicCardRow row)
    {
        NMMusicCard card = new NMMusicCard()
            .WithKind(row.Kind.ToString().ToLowerInvariant())
            .WithTitle(NoMercy.Rune.Words.Verbatim(row.Name))
            .WithLink(row.Link)
            .WithNumberOfItems(row.TrackCount);

        if (row.Cover is not null)
            card = card.WithCover(row.Cover);
        if (row.ColorPalette is not null)
            card = card.WithColorPalette(row.ColorPalette);
        if (row.Subtitle is not null)
            card = card.WithSubtitle(NoMercy.Rune.Words.Verbatim(row.Subtitle));

        return card;
    }
}
