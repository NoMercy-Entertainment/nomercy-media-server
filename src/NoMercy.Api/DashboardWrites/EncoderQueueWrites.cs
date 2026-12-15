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

using NoMercy.Pages.Dashboard.Actions;
using NoMercyQueue;
using NoMercyQueue.Core;

namespace NoMercy.Api.DashboardWrites;

/// <summary>Pause and resume of all background work: every queue, every held job and its processes.</summary>
public sealed class EncoderQueueWrites(QueueRunner queueRunner) : IEncoderQueueWrites
{
    // The panel shows "paused" when every queue an encode occupies is held.
    private static readonly string[] Family =
    [
        QueueNames.Encoder,
        QueueNames.EncoderGpu,
        QueueNames.EncoderCpu,
    ];

    public bool IsPaused() => Family.All(IsPausedOrFalse);

    public Task Pause(CancellationToken ct) => queueRunner.PauseAsync();

    public Task Resume(CancellationToken ct) => queueRunner.ResumeAsync();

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
