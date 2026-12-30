// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;

namespace NoMercy.Database.Queries.Music;

public static class TrackCoverBackfillQueries
{
    public static Task<List<TrackAlbumCover>> PendingAsync(
        MediaContext context,
        int batchSize,
        CancellationToken ct = default
    ) =>
        context
            .AlbumTrack.AsNoTracking()
            .Where(link => link.Track.Cover == null && link.Album.Cover != null)
            .Take(batchSize)
            .Select(link => new TrackAlbumCover(link.TrackId, link.Album.Cover ?? string.Empty))
            .ToListAsync(ct);

    public static Task<int> CopyIfMissingAsync(
        MediaContext context,
        TrackAlbumCover pair,
        CancellationToken ct = default
    ) =>
        context
            .Tracks.Where(track => track.Id == pair.TrackId && track.Cover == null)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(track => track.Cover, pair.Cover),
                ct
            );
}
