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

public static class MusicArtworkQueries
{
    public static async Task<Album?> FindTrackAlbumAsync(
        MediaContext context,
        Guid trackId,
        CancellationToken ct
    )
    {
        AlbumTrack? link = await context
            .AlbumTrack.Include(row => row.Album)
            .Where(row => row.TrackId == trackId)
            .FirstOrDefaultAsync(ct);
        return link?.Album;
    }

    public static Task<ReleaseGroup> FindReleaseGroupWithAlbumsAsync(
        MediaContext context,
        Guid id
    ) =>
        context
            .ReleaseGroups.Include(group => group.AlbumReleaseGroup)
                .ThenInclude(link => link.Album)
            .FirstAsync(group => group.Id == id);
}
