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

using NoMercy.Encoder.Execution;
using NoMercy.NmSystem.Domain;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Queue.MediaServer.Repositories;
using NoMercyQueue;
using NoMercyQueue.Core;
using NoMercyQueue.Core.Models;

namespace NoMercy.Api.DashboardWrites;

/// <summary>Pause and resume of the whole encoder: its queues and the ffmpeg processes already running.</summary>
public sealed class EncoderQueueWrites(
    QueueRunner queueRunner,
    IQueueTaskRepository queueTaskRepository,
    IEncoderProcessRegistry processRegistry,
    ProcessThrottle processThrottle
) : IEncoderQueueWrites
{
    // The music encoder still runs on the gpu and cpu lanes; encoder-task has no workers and would throw.
    private static readonly string[] Family =
    [
        QueueNames.Encoder,
        QueueNames.EncoderGpu,
        QueueNames.EncoderCpu,
    ];

    public bool IsPaused() => Family.All(IsPausedOrFalse);

    public async Task Pause(CancellationToken ct)
    {
        foreach (string queue in Family)
            await queueRunner.Pause(queue);

        List<QueueJobModel> running = await queueTaskRepository.GetRunningEncoderJobsAsync(
            UiLimits.MaximumTasksInList
        );
        processThrottle.SuspendEncodes(
            processRegistry,
            [.. running.Select(job => $"queue row {job.Id} ({job.Queue})")]
        );
    }

    // Wake the suspended encodes first, so one never races a newly reserved job for the hardware.
    public async Task Resume(CancellationToken ct)
    {
        processThrottle.ResumeEncodes(processRegistry);

        foreach (string queue in Family)
            await queueRunner.Resume(queue);
    }

    // A status read must survive a queue runner that is mid-teardown at shutdown.
    private bool IsPausedOrFalse(string queue)
    {
        try
        {
            return queueRunner.IsPaused(queue);
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
    }
}
