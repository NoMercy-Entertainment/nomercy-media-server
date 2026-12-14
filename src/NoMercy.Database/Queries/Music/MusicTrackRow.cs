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

using NoMercy.Database.Models.Music;

namespace NoMercy.Database.Queries.Music;

/// <summary>One track found by a search as one flat row: the first artist and the first album name it.</summary>
public sealed record MusicTrackRow(
    Guid Id,
    string Name,
    string? Cover,
    string? ColorPalette,
    string? Artist,
    Guid? AlbumId
)
{
    internal static IQueryable<MusicTrackRow> From(IQueryable<Track> tracks) =>
        tracks.Select(track => new MusicTrackRow(
            track.Id,
            track.Name,
            track.Cover,
            track._colorPalette,
            track
                .ArtistTrack.OrderBy(link => link.Artist.Name)
                .Select(link => link.Artist.Name)
                .FirstOrDefault(),
            track
                .AlbumTrack.OrderBy(link => link.Album.Name)
                .Select(link => (Guid?)link.AlbumId)
                .FirstOrDefault()
        ));
}
