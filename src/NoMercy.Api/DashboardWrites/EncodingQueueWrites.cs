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

using NoMercy.Api.Controllers.V1.Dashboard.Admin;
using NoMercy.Encoder.Execution;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.NmSystem.Extensions;
using NoMercy.NmSystem.NewtonSoftConverters;
using NoMercy.NmSystem.SystemCalls;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Queue.MediaServer.Repositories;
using NoMercyQueue.Core.Models;

namespace NoMercy.Api.DashboardWrites;

/// <summary>The encoder queue writes the dashboard runs; the old task routes call the same code.</summary>
public sealed class EncodingQueueWrites(
    IQueueTaskRepository repository,
    IEncoderProcessRegistry processRegistry
) : IEncodingQueueWrites
{
    public async Task<bool> Cancel(int jobId, CancellationToken ct)
    {
        QueueJobModel? job = await repository.DeleteJobAsync(jobId, ct);

        if (job is null)
            return false;

        // A running job keeps its ffmpeg after its row is gone, so the process is stopped here.
        VideoEncodeJob? payload = job.Payload.FromJson<VideoEncodeJob>();
        if (payload is not null && int.TryParse(payload.Id, out int mediaId))
            processRegistry.KillProcesses(mediaId);

        await DeleteSiblingOcrRows(job, ct);
        return true;
    }

    public Task<bool> SetPriority(int jobId, int priority, CancellationToken ct) =>
        repository.UpdateJobPriorityAsync(jobId, priority, ct);

    /// <summary>An OCR card stands for every OCR row of its folder: cancel removes the pending ones.</summary>
    private async Task DeleteSiblingOcrRows(QueueJobModel removed, CancellationToken ct)
    {
        MaintenanceJob? card = TasksController.ReadMaintenanceJob(removed);
        if (card is not { Dto.Kind: "subtitles" } || card.HostFolder.Length == 0)
            return;

        foreach (QueueJobModel row in await repository.GetEncoderQueueJobsAsync(ct))
        {
            MaintenanceJob? other = TasksController.ReadMaintenanceJob(row);
            if (other is not { Dto.Kind: "subtitles" } || other.HostFolder != card.HostFolder)
                continue;

            if (row.ReservedAt is not null)
            {
                Logger.Encoder($"OCR cancel kept running row {row.Id} of {card.HostFolder}");
                continue;
            }

            await repository.DeleteJobAsync(row.Id, ct);
        }
    }
}
