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
using Microsoft.EntityFrameworkCore.Storage;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Streams;

namespace NoMercy.Database.Queries.VideoFiles;

public static class VideoFileBackfillQueries
{
    public static Task<VideoFile?> FindAsync(MediaContext context, Ulid id, CancellationToken ct) =>
        context.VideoFiles.AsNoTracking().FirstOrDefaultAsync(file => file.Id == id, ct);

    public static Task<List<PendingAudioTrackFile>> ListWithoutAudioTracksAsync(
        MediaContext context,
        CancellationToken ct
    ) =>
        context
            .VideoFiles.AsNoTracking()
            // Only HLS masters list audio renditions.
            .Where(file => EF.Functions.Like(file.Filename, "%.m3u8"))
            .Where(file => !context.VideoFileAudioTracks.Any(track => track.VideoFileId == file.Id))
            .Select(file => new PendingAudioTrackFile(
                file.Id,
                file.Share,
                file.HostFolder,
                file.Filename
            ))
            .ToListAsync(ct);

    public static async Task StoreAudioTracksAsync(
        MediaContext context,
        List<VideoFileAudioTrack> tracks,
        CancellationToken ct
    )
    {
        context.VideoFileAudioTracks.AddRange(tracks);
        await context.SaveChangesAsync(ct);
    }

    public static Task<List<Ulid>> ListWithoutStreamsAsync(
        MediaContext context,
        CancellationToken ct
    ) =>
        context
            .VideoFiles.AsNoTracking()
            .Where(file => !context.VideoFileStreams.Any(row => row.VideoFileId == file.Id))
            .Select(file => file.Id)
            .ToListAsync(ct);

    public static async Task<bool> BackfillStreamsAsync(
        MediaContext context,
        Ulid fileId,
        CancellationToken ct
    )
    {
        // Taking the write lock before the read keeps a scan of the same file out.
        await using IDbContextTransaction transaction =
            await context.Database.BeginTransactionAsync(ct);

        VideoFile? file = await FindAsync(context, fileId, ct);
        if (file is null)
            return false;

        await context.SaveWithStreamsAsync([file], ct);
        await transaction.CommitAsync(ct);

        return await context.VideoFileStreams.AnyAsync(row => row.VideoFileId == fileId, ct);
    }

    public static async Task<List<VideoFileShareFolders>> ListShareFoldersAsync(
        MediaContext context,
        CancellationToken ct
    )
    {
        var rows = await context
            .VideoFiles.AsNoTracking()
            .Where(file => file.HostFolder != "")
            .Select(file => new { file.Share, file.HostFolder })
            .Distinct()
            .ToListAsync(ct);

        return
        [
            .. rows.GroupBy(row => row.Share)
                .Select(group => new VideoFileShareFolders(
                    group.Key,
                    [.. group.Select(row => row.HostFolder)]
                )),
        ];
    }
}
