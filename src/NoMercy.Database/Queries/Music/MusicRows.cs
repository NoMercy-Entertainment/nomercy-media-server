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

namespace NoMercy.Database.Queries.Music;

/// <summary>What a music row card is: an artist, an album, a playlist or a genre.</summary>
public enum MusicKind
{
    Artist,
    Album,
    Playlist,
    Genre,
}

/// <summary>One music card as one flat row. The page turns it into a kit card.</summary>
public sealed record MusicCardRow(
    MusicKind Kind,
    string Id,
    string Name,
    string? Cover,
    string? ColorPalette,
    string? Subtitle,
    int TrackCount
)
{
    /// <summary>The route of the card, the same as today's start page.</summary>
    public string Link =>
        Kind switch
        {
            MusicKind.Artist => $"/music/artists/{Id}",
            MusicKind.Album => $"/music/albums/{Id}",
            MusicKind.Playlist => $"/music/playlists/{Id}",
            MusicKind.Genre => $"/music/genres/{Id}",
            _ => throw new ArgumentOutOfRangeException(nameof(Kind), Kind, null),
        };
}
