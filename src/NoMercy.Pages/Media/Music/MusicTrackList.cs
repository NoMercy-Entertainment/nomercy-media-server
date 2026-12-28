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

using NoMercy.Pages.Media.Cards;

namespace NoMercy.Pages.Media.Music;

/// <summary>The list a page's tracks belong to: what the music hub plays, its page, and what a row shows.</summary>
public sealed record MusicTrackList(string Type, Guid Id, Uri Link)
{
    public const string AlbumColumn = "album";
    public const string ReleaseDateColumn = "releaseDate";

    /// <summary>An empty column where the album would stand, as on today's album page.</summary>
    public const string AlbumRoomColumn = "albumRoom";
    public const string ArtistsUnder = "artists";
    public const string AlbumsUnder = "albums";

    /// <summary>The artists and then the album on a phone and a tablet, the artists elsewhere, as today.</summary>
    public const string BothUnder = "both";

    public const string AlbumType = "album";
    public const string ArtistType = "artist";
    public const string PlaylistType = "playlist";
    public const string GenreType = "genre";
    public const string FavoritesType = "favorites";

    public IReadOnlyList<string> Columns { get; private init; } = [AlbumColumn, ReleaseDateColumn];

    /// <summary>The line under the name of a track.</summary>
    public string Under { get; private init; } = BothUnder;

    /// <summary>An album or an artist: the user can like it and add it to the queue.</summary>
    public bool IsRecord { get; private init; }

    /// <summary>The thing the head and the list of this page show.</summary>
    public string Shows => Shown.As(Type, Id.ToString());

    public static MusicTrackList Album(Guid id) =>
        new(AlbumType, id, AlbumPage($"{id}"))
        {
            Columns = [AlbumRoomColumn, ReleaseDateColumn],
            Under = ArtistsUnder,
            IsRecord = true,
        };

    public static MusicTrackList Artist(Guid id) =>
        new(ArtistType, id, ArtistPage($"{id}")) { Under = AlbumsUnder, IsRecord = true };

    public static MusicTrackList Playlist(Guid id) =>
        new(PlaylistType, id, PageOf("playlists", $"{id}"));

    public static MusicTrackList Genre(Guid id) => new(GenreType, id, PageOf("genres", $"{id}"));

    public static Uri AlbumPage(string id) => PageOf("albums", id);

    public static Uri ArtistPage(string id) => PageOf("artists", id);

    /// <summary>The tracks the user likes; the list is the user's own.</summary>
    public static MusicTrackList Favorites(Guid userId) =>
        new(FavoritesType, userId, new("/music/tracks", UriKind.Relative));

    private static Uri PageOf(string pages, string id) =>
        new($"/music/{pages}/{id}", UriKind.Relative);
}
