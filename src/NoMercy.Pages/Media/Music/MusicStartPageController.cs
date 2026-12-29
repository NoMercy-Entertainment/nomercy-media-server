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
using NoMercy.Pages.Media.Home;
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
public class MusicStartPageController(MusicQueries queries, MusicCardCovers covers) : MediaPage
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

    /// <summary>The big picture over the rows: the first card of the page, until another card has focus.</summary>
    [Slot]
    [ShowFor(Screen.Tv, Screen.Cast)]
    [UpdateOn(When.PageLoad), UpdateOn<MusicLike>]
    public async Task<NMHero?> BigPicture()
    {
        foreach (string row in (string[])[RecentlyPlayedRow, .. ChainedRows])
        {
            if (await CardsOf(row) is [{ } first, ..])
                return MusicTvRows.Hero(first);
        }

        return null;
    }

    // The albums the user played last, never shuffled. A play moves them, so the row reads fresh on each page load.
    // Today's web and phone start page has no such row.
    [Slot]
    [ShowFor(Screen.Tv, Screen.Cast)]
    [UpdateOn(When.PageLoad), UpdateOn<MusicLike>]
    [Words(RecentlyPlayedTitle)]
    public async Task<NMCarousel> RecentlyPlayed() =>
        Listed(RecentlyPlayedRow, RecentlyPlayedTitle, await CardsOf(RecentlyPlayedRow));

    [Slot]
    [UpdateOn<MusicLike>]
    [Words(FavoriteArtistsTitle)]
    public Task<NMCarousel> FavoriteArtists() =>
        Row(FavoriteArtistsRow, FavoriteArtistsTitle, null);

    [Slot]
    [UpdateOn<MusicLike>]
    [Words(FavoriteAlbumsTitle)]
    public Task<NMCarousel> FavoriteAlbums() => Row(FavoriteAlbumsRow, FavoriteAlbumsTitle, null);

    [Slot]
    [UpdateOn<Playlist>]
    [Words("music.playlists")]
    public Task<NMCarousel> Playlists() => Row(PlaylistsRow, "music.playlists", "/music/playlists");

    [Slot]
    [UpdateOn<Library>]
    [Words("nav.artists")]
    public Task<NMCarousel> Artists() => Row(ArtistsRow, "nav.artists", "/music/artists/letter/_");

    [Slot]
    [UpdateOn<Library>]
    [Words("nav.albums")]
    public Task<NMCarousel> Albums() => Row(AlbumsRow, "nav.albums", "/music/albums/letter/_");

    [Slot]
    [UpdateOn<Library>]
    [Words(GenresTitle, KitCards.OneItem, KitCards.GroupItems)]
    public Task<NMCarousel> Genres() => Row(GenresRow, GenresTitle, "/music/genres/letter/_");

    private const string RecentlyPlayedRow = "recently-played";
    private const string FavoriteArtistsRow = "favorite-artists";
    private const string FavoriteAlbumsRow = "favorite-albums";
    private const string PlaylistsRow = "playlists";
    private const string ArtistsRow = "artists";
    private const string AlbumsRow = "albums";
    private const string GenresRow = "genres";

    // The rows in the order they are on the page.
    private static readonly string[] ChainedRows =
    [
        FavoriteArtistsRow,
        FavoriteAlbumsRow,
        PlaylistsRow,
        ArtistsRow,
        AlbumsRow,
        GenresRow,
    ];

    private readonly Dictionary<string, List<MusicCardRow>> _cards = [];

    /// <summary>The cards of one row, read once per request.</summary>
    private async Task<List<MusicCardRow>> CardsOf(string row)
    {
        if (_cards.TryGetValue(row, out List<MusicCardRow>? known))
            return known;

        Guid userId = ClientInfo.Account.UserId();

        return _cards[row] = row switch
        {
            RecentlyPlayedRow => await queries.RecentlyPlayedAlbums(userId, RowSize, Aborted),
            FavoriteArtistsRow => await queries.FavoriteArtists(userId, RowSize, Aborted),
            FavoriteAlbumsRow => await queries.FavoriteAlbums(userId, RowSize, Aborted),
            PlaylistsRow => await covers.FillAsync(
                userId,
                await queries.Playlists(userId, RowSize, Aborted),
                Aborted
            ),
            ArtistsRow => await queries.NewestArtists(userId, RowSize, Aborted),
            AlbumsRow => await queries.NewestAlbums(userId, RowSize, Aborted),
            GenresRow => await covers.FillAsync(
                userId,
                await queries.BiggestGenres(userId, RowSize, Aborted),
                Aborted
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(row)),
        };
    }

    // Only the desktop page has skip links, so another screen reads no other row for them.
    private async Task<RowChain> Chain()
    {
        List<string> filled = [];
        if (ClientInfo.Device.Screen == Screen.Desktop)
        {
            foreach (string row in ChainedRows)
            {
                if ((await CardsOf(row)).Count > 0)
                    filled.Add(row);
            }
        }

        return new(filled, HasContinue: false);
    }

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

    private async Task<NMCarousel> Row(string id, Text title, string? moreLink)
    {
        NMCarousel row = (await Chain()).Link(
            Listed(id, title, InOrder(id, await CardsOf(id))),
            id
        );

        if (moreLink is not null)
            row = row.WithMoreLink(moreLink);

        return row;
    }

    /// <summary>A row in the order the cards come in.</summary>
    private NMCarousel Listed(string id, Text title, IEnumerable<MusicCardRow> cards) =>
        new NMCarousel()
            .WithId(id)
            .WithTitle(title)
            .WithItems(
                cards.Select(card => MusicGroupCards.CardOn(card, ClientInfo.Device.Screen))
            );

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

    internal static string KindOf(MusicCardRow row) => row.Kind.ToString().ToLowerInvariant();

    internal static string ShownBy(MusicCardRow row) => Shown.As(KindOf(row), row.Id);

    internal static string? ColorOf(MusicCardRow row) =>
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
        if (BylineOf(row) is { } byline)
            card.WithByline(byline);

        return card;
    }

    /// <summary>The artist of an album: the TV hero names it under the title. The other kinds keep a note there.</summary>
    internal static string? BylineOf(MusicCardRow row) =>
        row.Kind switch
        {
            MusicKind.Album => row.Subtitle,
            _ => null,
        };
}
