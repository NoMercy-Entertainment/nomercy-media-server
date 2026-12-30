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

using NoMercy.Database;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Queries.Music;

namespace NoMercy.MediaProcessing.Images.Palettes.Sources;

public class TrackPaletteSource() : PaletteSource<Track, Guid>("track", ForTrackAsync)
{
    private static async Task<PaletteResult> ForTrackAsync(
        MediaContext db,
        Track track,
        Guid id,
        CancellationToken ct
    )
    {
        Album? album = await MusicArtworkQueries.FindTrackAlbumAsync(db, id, ct);
        if (MatchingAlbumPalette(track, album) is { } palette)
            return PaletteResult.Success(palette);

        return await PaletteArtwork.ForCachedCoverAsync(track.Cover);
    }

    private static string? MatchingAlbumPalette(Track track, Album? album)
    {
        if (album is null || (track.Cover is not null && track.Cover != album.Cover))
            return null;

        string? palette = album._colorPalette;
        if (string.IsNullOrEmpty(palette) || palette == ColorPalette.NoImageJson)
            return null;

        return palette;
    }
}
