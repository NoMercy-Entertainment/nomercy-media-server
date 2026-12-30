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

public static class CoverRepairQueries
{
    public static Task<List<(Guid Id, string Cover)>> ArtistsAsync(MediaContext context) =>
        CoversAsync(context.Artists);

    public static Task<List<(Guid Id, string Cover)>> AlbumsAsync(MediaContext context) =>
        CoversAsync(context.Albums);

    private static Task<List<(Guid Id, string Cover)>> CoversAsync<TRow>(DbSet<TRow> rows)
        where TRow : class =>
        rows.AsNoTracking()
            .Where(row =>
                EF.Property<string>(row, nameof(Artist.Cover)) != null
                && EF.Property<string>(row, nameof(Artist.Cover)) != ""
            )
            .Select(row => new ValueTuple<Guid, string>(
                EF.Property<Guid>(row, nameof(Artist.Id)),
                EF.Property<string>(row, nameof(Artist.Cover))
            ))
            .ToListAsync();

    public static Task<List<Guid>> ReleaseGroupsAsync(
        MediaContext context,
        List<Guid> missingAlbumIds
    ) =>
        context
            .AlbumReleaseGroup.AsNoTracking()
            .Where(link => missingAlbumIds.Contains(link.AlbumId))
            .Select(link => link.ReleaseGroupId)
            .Distinct()
            .ToListAsync();

    public static async Task<
        List<(Ulid FolderId, string HostFolder, Guid AlbumId, Ulid LibraryId)>
    > MissingArtistsAsync(MediaContext context)
    {
        var rows = await context
            .Tracks.AsNoTracking()
            .Where(track => !track.ArtistTrack.Any() && track.HostFolder != null)
            .SelectMany(
                track => track.AlbumTrack,
                (track, album) =>
                    new
                    {
                        track.FolderId,
                        track.HostFolder,
                        album.AlbumId,
                        LibraryId = track
                            .LibraryTrack.Select(link => link.LibraryId)
                            .FirstOrDefault(),
                    }
            )
            .Distinct()
            .ToListAsync();

        return rows.ConvertAll(row =>
            (row.FolderId, row.HostFolder ?? string.Empty, row.AlbumId, row.LibraryId)
        );
    }
}
