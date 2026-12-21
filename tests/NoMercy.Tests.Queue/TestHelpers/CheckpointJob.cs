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
using NoMercy.NmSystem.Lifecycle;
using NoMercyQueue.Core.Interfaces;

namespace NoMercy.Tests.Queue.TestHelpers;

/// <summary>A job of two items: after the first it stops at a pause checkpoint like a real scan.</summary>
public class CheckpointJob : IShouldQueue
{
    public sealed class Probe
    {
        public TaskCompletionSource Started { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource FirstItemDone { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource SecondItemStarted { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    /// <summary>What the job does with the cancellation a host stop throws into its checkpoint.</summary>
    public enum StopReaction
    {
        Rethrows,
        SkipsTheItem,
        ReportsAnotherError,
    }

    public static readonly ConcurrentDictionary<string, Probe> Probes = new();

    public string QueueName { get; set; } = string.Empty;
    public int Priority => 0;
    public string ProbeKey { get; set; } = string.Empty;
    public StopReaction OnStop { get; set; }

    public async Task Handle()
    {
        Probe probe = Probes[ProbeKey];
        probe.Started.TrySetResult();
        await probe.FirstItemDone.Task;
        try
        {
            await BackgroundWork.WaitWhilePausedAsync();
        }
        catch (OperationCanceledException stopped) when (OnStop != StopReaction.Rethrows)
        {
            if (OnStop == StopReaction.SkipsTheItem)
                return;
            throw new InvalidOperationException("No release found for this folder.", stopped);
        }
        probe.SecondItemStarted.TrySetResult();
    }
}
