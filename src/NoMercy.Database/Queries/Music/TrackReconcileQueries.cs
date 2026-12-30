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

public static class TrackReconcileQueries
{
    public static Task<List<Guid>> ListTrackIdsAsync(
        MediaContext context,
        List<string> hostFolders,
        string filename,
        CancellationToken ct
    ) =>
        context
            .Tracks.AsNoTracking()
            .Where(track =>
                track.HostFolder != null
                && hostFolders.Contains(track.HostFolder)
                && track.Filename == filename
            )
            .Select(track => track.Id)
            .ToListAsync(ct);

    public static Task<List<Guid>> ListTrackIdsAtPathAsync(
        MediaContext context,
        string hostFolder,
        string filename,
        CancellationToken ct
    ) =>
        context
            .Tracks.AsNoTracking()
            .Where(track => track.HostFolder == hostFolder && track.Filename == filename)
            .Select(track => track.Id)
            .ToListAsync(ct);

    public static Task<List<ReconciledTrackRow>> ListLocatedTracksAsync(
        MediaContext context,
        Ulid folderId,
        CancellationToken ct
    ) =>
        context
            .Tracks.AsNoTracking()
            .Where(track =>
                track.FolderId == folderId
                && track.HostFolder != null
                && track.HostFolder != ""
                && track.Filename != null
                && track.Filename != ""
            )
            .Select(track => new ReconciledTrackRow(
                track.Id,
                EF.Property<string>(track, nameof(Track.HostFolder)),
                EF.Property<string>(track, nameof(Track.Filename)),
                track.MissingSince,
                track.TrackNumber,
                track.Duration
            ))
            .ToListAsync(ct);

    public static Task<int> SetHostFolderAsync(
        MediaContext context,
        Ulid folderId,
        string original,
        string normalized,
        CancellationToken ct
    ) =>
        context
            .Tracks.Where(track => track.FolderId == folderId && track.HostFolder == original)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(track => track.HostFolder, normalized),
                ct
            );

    public static Task<bool> IsTrackFileOwnedAsync(
        MediaContext context,
        string hostFolder,
        string filename,
        CancellationToken ct
    ) =>
        context
            .Tracks.AsNoTracking()
            .AnyAsync(track => track.HostFolder == hostFolder && track.Filename == filename, ct);
}
