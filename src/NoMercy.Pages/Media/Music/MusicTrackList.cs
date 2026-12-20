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

namespace NoMercy.Pages.Media.Music;

/// <summary>The list a page's tracks belong to, as the music hub starts playback on it: a type and an id.</summary>
public sealed record MusicTrackList(string Type, Guid Id)
{
    public const string AlbumType = "album";
    public const string ArtistType = "artist";
    public const string PlaylistType = "playlist";
    public const string GenreType = "genre";
    public const string FavoritesType = "favorites";

    public static MusicTrackList Album(Guid id) => new(AlbumType, id);

    public static MusicTrackList Artist(Guid id) => new(ArtistType, id);

    public static MusicTrackList Playlist(Guid id) => new(PlaylistType, id);

    public static MusicTrackList Genre(Guid id) => new(GenreType, id);

    /// <summary>The tracks the user likes; the list is the user's own.</summary>
    public static MusicTrackList Favorites(Guid userId) => new(FavoritesType, userId);
}
