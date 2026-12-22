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

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NoMercy.Database.Infrastructure;
using NoMercy.Database.Models.Media;

namespace NoMercy.Database.Streams;

public static class VideoFileStreamStore
{
    /// <summary>
    /// Saves the pending changes of the context together with fresh stream rows for the
    /// given files. The old rows go inside the same transaction, so two writers of one
    /// file never leave doubles.
    /// </summary>
    public static async Task SaveWithStreamsAsync(
        this MediaContext context,
        IReadOnlyList<VideoFile> files,
        CancellationToken ct = default
    )
    {
        await using IDbContextTransaction? transaction = await context.BeginUnlessOpenAsync(ct);

        List<VideoFileStream> rows = [];
        foreach (VideoFile file in files)
            rows.AddRange(
                VideoFileStreamMapper.Map(
                    file,
                    await context.Metadata.FindAsync([file.MetadataId], ct)
                )
            );

        List<Ulid> fileIds = [.. files.Select(file => file.Id)];
        await context
            .VideoFileStreams.Where(row => fileIds.Contains(row.VideoFileId))
            .ExecuteDeleteAsync(ct);

        context.VideoFileStreams.AddRange(rows);
        await context.SaveChangesAsync(ct);

        if (transaction is not null)
            await transaction.CommitAsync(ct);

        // The next save of a file deletes these rows past the tracker, which would
        // then try to delete them again with the file.
        foreach (VideoFileStream row in rows)
            context.Entry(row).State = EntityState.Detached;
    }
}
