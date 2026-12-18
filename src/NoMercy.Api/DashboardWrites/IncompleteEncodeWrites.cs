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

using NoMercy.Database.Models.Encoder;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Queries.Encoder;
using NoMercy.MediaProcessing.Jobs;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.Pages.Dashboard.Actions;

namespace NoMercy.Api.DashboardWrites;

/// <summary>The incomplete-encode writes the dashboard runs; the old queue routes call the same code.</summary>
public sealed class IncompleteEncodeWrites(
    IncompleteEncodeQueries repository,
    IncompleteEncodeEdits edits,
    IJobDispatcher jobDispatcher
) : IIncompleteEncodeWrites
{
    public async Task<bool> Delete(int id, CancellationToken ct)
    {
        IncompleteEncode? row = await repository.FindAsync(id);

        if (row is null)
            return false;

        await edits.RemoveAsync(row);
        return true;
    }

    public async Task<EncodeRetry> Retry(int id, CancellationToken ct)
    {
        IncompleteEncode? row = await repository.FindAsync(id);

        if (row is null)
            return EncodeRetry.NotFound;

        EncodeRetry outcome = await Dispatch(row);

        if (outcome == EncodeRetry.Queued)
            await edits.RemoveAsync(row);

        return outcome;
    }

    private async Task<EncodeRetry> Dispatch(IncompleteEncode row)
    {
        if (!Ulid.TryParse(row.FolderId, out Ulid folderId))
            return EncodeRetry.FolderInvalid;

        FolderLibrary? folderLibrary = await repository.FindFolderLibraryAsync(folderId);

        if (folderLibrary is null)
            return EncodeRetry.FolderLibraryMissing;

        if (row.MediaId is < int.MinValue or > int.MaxValue)
            return EncodeRetry.MediaOutOfRange;

        VideoFile? videoFile = await repository.FindVideoFileForMediaAsync((int)row.MediaId);

        if (videoFile is null)
            return EncodeRetry.VideoFileMissing;

        return Queue(row, folderLibrary, videoFile);
    }

    private EncodeRetry Queue(
        IncompleteEncode row,
        FolderLibrary folderLibrary,
        VideoFile videoFile
    )
    {
        string inputFile =
            videoFile.HostFolder.TrimEnd('/') + "/" + videoFile.Filename.TrimStart('/');

        try
        {
            jobDispatcher.DispatchJob<VideoEncodeJob>(
                folderLibrary.LibraryId,
                folderLibrary.FolderId,
                row.MediaId.ToString(),
                inputFile
            );

            return EncodeRetry.Queued;
        }
        catch (InvalidOperationException)
        {
            return EncodeRetry.QueueStopped;
        }
    }
}
