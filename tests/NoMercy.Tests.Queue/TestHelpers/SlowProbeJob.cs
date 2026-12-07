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

using System.Collections.Concurrent;
using NoMercyQueue.Core.Interfaces;
using NoMercyQueue.Core.Resources;

namespace NoMercy.Tests.Queue.TestHelpers;

/// <summary>Runs until the test completes or faults its <see cref="Probe.Finish"/>.</summary>
public class SlowProbeJob : IShouldQueue, IHasResourceRequirement
{
    public sealed class Probe
    {
        public TaskCompletionSource Started { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Finish { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Runs;
    }

    public static readonly ConcurrentDictionary<string, Probe> Probes = new();

    public string QueueName { get; set; } = string.Empty;
    public int Priority => 0;

    public string ProbeKey { get; set; } = string.Empty;
    public ResourceRequirement? ResourceRequirement { get; set; }

    public Task Handle()
    {
        Probe probe = Probes[ProbeKey];
        Interlocked.Increment(ref probe.Runs);
        probe.Started.TrySetResult();
        return probe.Finish.Task;
    }
}
