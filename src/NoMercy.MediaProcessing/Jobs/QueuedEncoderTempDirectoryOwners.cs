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
using Microsoft.Extensions.Logging.Abstractions;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Queries.Jobs;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Encoder.Orchestration;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercyQueue;
using NoMercyQueue.Core;

namespace NoMercy.MediaProcessing.Jobs;

/// <summary>
/// Maps every waiting or running <see cref="VideoEncodeJob"/> in the queue to
/// the working folder it writes under the transcode root, so the boot sweep
/// keeps it. A coordinator that already recorded its output directory answers
/// from the payload; a job that has not started yet is resolved the way its
/// own Handle does, through the movie or episode folder name.
/// </summary>
public class QueuedEncoderTempDirectoryOwners(
    IDbContextFactory<QueueContext> queueContextFactory,
    IDbContextFactory<MediaContext> mediaContextFactory
) : IEncoderTempDirectoryOwners
{
    private static readonly string[] EncoderQueues =
    [
        QueueNames.Encoder,
        QueueNames.EncoderTask,
        QueueNames.EncoderGpu,
        QueueNames.EncoderCpu,
    ];

    public async Task<IReadOnlyCollection<string>> GetOwnedTempDirectoriesAsync(
        CancellationToken ct
    )
    {
        List<string> payloads = await ReadEncoderPayloadsAsync(ct);
        List<string> owned = [];
        MediaContext? mediaContext = null;
        async Task<MediaContext> OpenMediaAsync() =>
            mediaContext ??= await mediaContextFactory.CreateDbContextAsync(ct);

        try
        {
            foreach (string payload in payloads)
            {
                string? tempDir = await ResolveTempDirectoryAsync(payload, OpenMediaAsync, ct);
                if (tempDir is not null)
                    owned.Add(tempDir);
            }
        }
        finally
        {
            if (mediaContext is not null)
                await mediaContext.DisposeAsync();
        }

        return owned;
    }

    private static async Task<string?> ResolveTempDirectoryAsync(
        string payload,
        Func<Task<MediaContext>> openMedia,
        CancellationToken ct
    )
    {
        // A bad payload must propagate so the caller keeps directories of unknown ownership.
        if (SerializationHelper.Deserialize<object>(payload) is not VideoEncodeJob job)
            return null;

        string? outputDirectory = job.Coordinator?.OutputDirectory;
        if (string.IsNullOrEmpty(outputDirectory))
            outputDirectory = await ResolveOutputDirectoryAsync(job, await openMedia(), ct);

        return EncoderTempDirectory.MirroredPath(outputDirectory);
    }

    private async Task<List<string>> ReadEncoderPayloadsAsync(CancellationToken ct)
    {
        await using QueueContext context = await queueContextFactory.CreateDbContextAsync(ct);
        return await JobQueries.PayloadsForQueuesAsync(context, EncoderQueues, ct);
    }

    private static async Task<string?> ResolveOutputDirectoryAsync(
        VideoEncodeJob job,
        MediaContext mediaContext,
        CancellationToken ct
    )
    {
        Folder? folder = await FolderQueries.FindWithLibrariesAsync(mediaContext, job.FolderId, ct);
        if (folder is null)
            return null;

        job.LoggerFactory = NullLoggerFactory.Instance;
        VideoEncodeJob.FileMetadata metadata = await job.GetFileMetaData(folder, mediaContext);
        return metadata.Success switch
        {
            true => metadata.Path,
            false => null,
        };
    }
}
