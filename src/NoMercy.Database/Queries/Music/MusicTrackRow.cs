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

/// <summary>One track found by a search as one flat row: the first stored artist and the first album by name.</summary>
public sealed record MusicTrackRow(
    Guid Id,
    string Name,
    string? Cover,
    string? ColorPalette,
    string? Artist,
    Guid? AlbumId
)
{
    internal static IQueryable<MusicTrackRow> From(MediaContext context, IQueryable<Track> tracks)
    {
        IQueryable<StoredArtist> artists = StoredArtist.In(context);

        return tracks.Select(track => new MusicTrackRow(
            track.Id,
            track.Name,
            track.Cover,
            track._colorPalette,
            artists
                .Where(link => link.TrackId == track.Id)
                .OrderBy(link => link.Place)
                .Select(link => link.Name)
                .FirstOrDefault(),
            track
                .AlbumTrack.OrderBy(link => link.Album.Name)
                .Select(link => (Guid?)link.AlbumId)
                .FirstOrDefault()
        ));
    }
}
