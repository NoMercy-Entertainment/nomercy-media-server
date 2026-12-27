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
using NoMercy.Database;
using NoMercy.Database.Queries.Music;
using NoMercy.Database.Queries.Shared;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Extensions;
using NoMercy.NmSystem.Testing;
using NoMercy.Pages.Media.Cards;
using NoMercy.Pages.Media.Changes;
using NoMercy.Rune;
using KitColorPalette = NoMercy.Kit.ColorPalette;
using Library = NoMercy.Database.Models.Libraries.Library;
using Playlist = NoMercy.Database.Models.Music.Playlist;

namespace NoMercy.Pages.Media.Music;

/// <summary>The music start page as a Rune page, beside today's GET /music/start, which old clients keep reading.</summary>
[Tags("Music")]
// The apps open this screen at "/music/start" (web and kmp); the frame lists the page under that path.
[Page("pages/music/start", Title = "nav.music")]
[Authorize(Policy = MediaPermissionKeys.MusicRead)]
public class MusicStartPageController(MusicQueries queries) : MediaPage
{
    /// <summary>The ability an app names to get the top items: today only the web app asks without "version=lolomo".</summary>
    public const string TopItemsAbility = "music_top_items";

    public static bool ShowsTopItems(Device device) => device.Supports(TopItemsAbility);

    // The most listened artist, album and playlist. A like or a play moves them.
    // Today's TV rows ("version=lolomo") leave them out, so a TV and a cast screen get none.
    [Slot]
    [ShowFor(Screen.Phone, Screen.Tablet, Screen.Desktop)]
    [UpdateOn(When.PageLoad), UpdateOn<MusicLike>]
    [Words(MostListenedArtistTitle, MostListenedAlbumTitle, MostListenedPlaylistTitle)]
    public async Task<NMContainer?> TopItems()
    {
        if (!ShowsTopItems(ClientInfo.Device))
            return null;

        Guid userId = ClientInfo.Account.UserId();
        MusicCardRow? artist = await queries.TopArtist(userId, Aborted);
        MusicCardRow? album = await queries.TopAlbum(userId, Aborted);
        MusicCardRow? playlist = await queries.TopPlaylist(userId, Aborted);

        return new NMContainer()
            .WithId("top-items")
            .WithItems([
                Top(artist, "favorite-artist", MostListenedArtistTitle),
                Top(album, "favorite-album", MostListenedAlbumTitle),
                Top(playlist, "favorite-playlist", MostListenedPlaylistTitle),
            ]);
    }

    // The albums the user played last, never shuffled. A play moves them, so the row reads fresh on each page load.
    // Today's web and phone start page has no such row.
    [Slot]
    [ShowFor(Screen.Tv, Screen.Cast)]
    [UpdateOn(When.PageLoad), UpdateOn<MusicLike>]
    [Words(RecentlyPlayedTitle)]
    public async Task<NMCarousel> RecentlyPlayed() =>
        Listed(
            "recently-played",
            RecentlyPlayedTitle,
            await queries.RecentlyPlayedAlbums(ClientInfo.Account.UserId(), RowSize, Aborted)
        );

    [Slot]
    [UpdateOn<MusicLike>]
    [Words(FavoriteArtistsTitle)]
    public async Task<NMCarousel> FavoriteArtists() =>
        Row(
            "favorite-artists",
            FavoriteArtistsTitle,
            null,
            await queries.FavoriteArtists(ClientInfo.Account.UserId(), RowSize, Aborted)
        );

    [Slot]
    [UpdateOn<MusicLike>]
    [Words(FavoriteAlbumsTitle)]
    public async Task<NMCarousel> FavoriteAlbums() =>
        Row(
            "favorite-albums",
            FavoriteAlbumsTitle,
            null,
            await queries.FavoriteAlbums(ClientInfo.Account.UserId(), RowSize, Aborted)
        );

    [Slot]
    [UpdateOn<Playlist>]
    [Words("music.playlists")]
    public async Task<NMCarousel> Playlists() =>
        Row(
            "playlists",
            "music.playlists",
            "/music/playlists",
            await queries.Playlists(ClientInfo.Account.UserId(), RowSize, Aborted)
        );

    [Slot]
    [UpdateOn<Library>]
    [Words("nav.artists")]
    public async Task<NMCarousel> Artists() =>
        Row(
            "artists",
            "nav.artists",
            "/music/artists/letter/_",
            await queries.NewestArtists(ClientInfo.Account.UserId(), RowSize, Aborted)
        );

    [Slot]
    [UpdateOn<Library>]
    [Words("nav.albums")]
    public async Task<NMCarousel> Albums() =>
        Row(
            "albums",
            "nav.albums",
            "/music/albums/letter/_",
            await queries.NewestAlbums(ClientInfo.Account.UserId(), RowSize, Aborted)
        );

    [Slot]
    [UpdateOn<Library>]
    [Words(GenresTitle, KitCards.OneItem, KitCards.GroupItems)]
    public async Task<NMCarousel> Genres()
    {
        List<MusicCardRow> genres = await queries.BiggestGenres(
            ClientInfo.Account.UserId(),
            RowSize,
            Aborted
        );
        NMCarousel row = new NMCarousel()
            .WithId(GenresRow)
            .WithTitle(new Text(GenresTitle))
            .WithMoreLink("/music/genres/letter/_")
            .WithItems(InOrder(GenresRow, genres).Select(GenreCard));

        return row;
    }

    private const string GenresRow = "genres";
    private const string GenresTitle = "library.base.genres";
    private const string RecentlyPlayedTitle = "music.recently_played";
    private const string FavoriteArtistsTitle = "music.favorite_artists";
    private const string FavoriteAlbumsTitle = "music.favorite_albums";
    private const string MostListenedArtistTitle = "components.cards.most_listened_artist";
    private const string MostListenedAlbumTitle = "components.cards.most_listened_album";
    private const string MostListenedPlaylistTitle = "components.cards.most_listened_playlist";

    // Today's GET /music/start loads this many cards per row for every screen, and sends them all.
    private const int RowSize = UiLimits.MaximumCardsInCarousel;

    // The store keeps "/name.jpg"; the server serves music images under this folder.
    private const string MusicImages = "/images/music";

    internal static string? Served(string? cover) =>
        string.IsNullOrEmpty(cover) switch
        {
            true => null,
            false => MusicImages + cover,
        };

    // Without a named order a row shuffles per load, as on today's route.
    // With the test seed the order is the same each time, and the same as the old route's.
    internal static MusicCardRow[] Shuffled(IEnumerable<MusicCardRow> cards)
    {
        MusicCardRow[] shuffled = [.. cards];
        RandomSeed.NewRandom().Shuffle(shuffled);

        return shuffled;
    }

    private IEnumerable<MusicCardRow> InOrder(string row, List<MusicCardRow> cards) =>
        RowOrder.IsHeld switch
        {
            true => RowOrder.Sort(row, cards, card => card.Id),
            false => Shuffled(cards),
        };

    private NMCarousel Row(string id, Text title, string? moreLink, List<MusicCardRow> cards)
    {
        NMCarousel row = Listed(id, title, InOrder(id, cards));

        if (moreLink is not null)
            row = row.WithMoreLink(moreLink);

        return row;
    }

    /// <summary>A row in the order the cards come in.</summary>
    private static NMCarousel Listed(string id, Text title, IEnumerable<MusicCardRow> cards) =>
        new NMCarousel().WithId(id).WithTitle(title).WithItems(cards.Select(Card));

    // A top item is the wide home card: the large line says what it is, the name sits under it.
    internal static NMMusicHomeCard? Top(MusicCardRow? row, string id, Text label)
    {
        if (row is null)
            return null;

        NMMusicHomeCard card = new NMMusicHomeCard()
            .WithId(id)
            .WithShows(ShownBy(row))
            .WithKind(KindOf(row))
            .WithTitle(NoMercy.Rune.Words.Verbatim(row.Name))
            .WithLabel(label)
            .WithLink(row.Link);
        Dress(row, card.WithCover, card.WithColor, card.WithColorPalette);

        return card;
    }

    // The two card types share no base with these setters, and a setter changes the card itself.
    private static void Dress<TCard>(
        MusicCardRow row,
        Func<string, TCard> setCover,
        Func<string, TCard> setColor,
        Func<KitColorPalette, TCard> setPalette
    )
    {
        if (Served(row.Cover) is { } cover)
            setCover(cover);
        if (ColorOf(row) is { } color)
            setColor(color);
        if (KitPalette.OfStored(row.ColorPalette) is { } palette)
            setPalette(palette);
    }

    private static string KindOf(MusicCardRow row) => row.Kind.ToString().ToLowerInvariant();

    private static string ShownBy(MusicCardRow row) => Shown.As(KindOf(row), row.Id);

    private static string? ColorOf(MusicCardRow row) =>
        CardColor.Pick(ColorPalette.FromJsonOrNull(row.ColorPalette)?.Cover);

    /// <summary>The second line of a music card: its kind and how many tracks it holds (kit music-card).</summary>
    /// <remarks>Each kind has its own key for one track: the server picks the number, so no language needs plural rules.</remarks>
    public const string ArtistTracks = "music.artist_tracks";
    public const string ArtistTracksOne = "music.artist_tracks_one";
    public const string AlbumTracks = "music.album_tracks";
    public const string AlbumTracksOne = "music.album_tracks_one";
    public const string PlaylistTracks = "music.playlist_tracks";
    public const string PlaylistTracksOne = "music.playlist_tracks_one";

    private static Text TracksLine(MusicCardRow row)
    {
        object values = new { count = row.TrackCount };
        return (row.Kind, row.TrackCount) switch
        {
            (MusicKind.Artist, 1) => new Text(ArtistTracksOne, values),
            (MusicKind.Artist, _) => new Text(ArtistTracks, values),
            (MusicKind.Playlist, 1) => new Text(PlaylistTracksOne, values),
            (MusicKind.Playlist, _) => new Text(PlaylistTracks, values),
            (_, 1) => new Text(AlbumTracksOne, values),
            _ => new Text(AlbumTracks, values),
        };
    }

    [Words(
        ArtistTracks,
        ArtistTracksOne,
        AlbumTracks,
        AlbumTracksOne,
        PlaylistTracks,
        PlaylistTracksOne
    )]
    internal static NMMusicCard Card(MusicCardRow row)
    {
        NMMusicCard card = new NMMusicCard()
            .WithShows(ShownBy(row))
            .WithKind(KindOf(row))
            .WithTitle(NoMercy.Rune.Words.Verbatim(row.Name))
            .WithSubtitle(TracksLine(row))
            .WithLink(row.Link);
        Dress(row, card.WithCover, card.WithColor, card.WithColorPalette);

        return card;
    }

    /// <summary>A genre is a group of tracks, so it takes the kit's group card with square covers.</summary>
    internal static NMGroupCard GenreCard(MusicCardRow row)
    {
        NMGroupCard card = new NMGroupCard()
            .WithShows(ShownBy(row))
            .WithKind("genre")
            .WithTitle(NoMercy.Rune.Words.Verbatim(row.Name.ToTitleCase()))
            .WithSubtitle(KitCards.CountOf(row.TrackCount))
            .WithLink(row.Link)
            .WithItemShape("square")
            .WithHaveItems(row.TrackCount)
            .WithNumberOfItems(row.TrackCount);

        if (ColorOf(row) is { } color)
            card = card.WithAccentColor(color);

        return card;
    }
}
