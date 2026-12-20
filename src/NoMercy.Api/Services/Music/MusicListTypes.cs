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

namespace NoMercy.Api.Services.Music;

/// <summary>The list types StartPlaybackCommand starts a track on.</summary>
public static class MusicListTypes
{
    public const string Track = "track";
    public const string Playlist = "playlist";
    public const string Album = "album";
    public const string Artist = "artist";
    public const string Genre = "genre";

    /// <summary>The tracks the caller likes; the list id is the caller's own id.</summary>
    public const string Favorites = "favorites";

    public static readonly IReadOnlyList<string> Accepted =
    [
        Track,
        Playlist,
        Album,
        Artist,
        Genre,
        Favorites,
    ];
}
