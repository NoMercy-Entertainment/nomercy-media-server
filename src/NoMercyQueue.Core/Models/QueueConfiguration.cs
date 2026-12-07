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

namespace NoMercyQueue.Core.Models;

public record QueueConfiguration
{
    public Dictionary<string, int> WorkerCounts { get; init; } = new();

    /// <summary>Per queue: how long a worker stays with one job before it lets the job run on alone. Absent = no limit.</summary>
    public Dictionary<string, TimeSpan> JobTimeouts { get; init; } = new();

    /// <summary>How long a job on a queue in <see cref="JobTimeouts"/> may run in total before it is failed. Null = no limit.</summary>
    public TimeSpan? DetachedJobTimeout { get; init; }

    /// <summary>Per queue: how many jobs may run on without their worker. At this count a worker stays with its job.</summary>
    public int MaxDetachedJobs { get; init; } = 1;

    public byte MaxAttempts { get; init; } = 3;
    public int PollingIntervalMs { get; init; } = 1000;
}
