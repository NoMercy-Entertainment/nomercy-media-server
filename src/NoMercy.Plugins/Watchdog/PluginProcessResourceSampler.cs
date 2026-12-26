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
using NoMercy.PluginSdk.OutOfProcess;

namespace NoMercy.PluginSdk.Watchdog;

/// <summary>
/// Measures a plugin that has a process of its own. One inside the server
/// process has no counter of its own, so its sample is null and it is left alone.
/// </summary>
public sealed class PluginProcessResourceSampler(
    PluginProcessSupervisor supervisor,
    TimeProvider clock
) : IPluginResourceSampler
{
    private const double WholeProcessor = 100;

    private readonly ConcurrentDictionary<Ulid, Reading> _last = new();

    public PluginResourceSample? Sample(Ulid pluginId)
    {
        if (
            supervisor.ProcessOf(pluginId) is not { } process
            || process.MeasureUsage() is not { } usage
        )
        {
            _last.TryRemove(pluginId, out _);

            return null;
        }

        Reading now = new(process, usage.ProcessorTime, clock.GetTimestamp());
        Reading before = _last.GetValueOrDefault(pluginId, now);
        _last[pluginId] = now;

        return new PluginResourceSample(ProcessorPercent(before, now), usage.MemoryBytes);
    }

    /// <summary>One busy processor is 100. Zero on the first look at a process.</summary>
    private double ProcessorPercent(Reading before, Reading now)
    {
        TimeSpan elapsed = clock.GetElapsedTime(before.Timestamp, now.Timestamp);

        if (before.Process != now.Process || elapsed <= TimeSpan.Zero)
            return 0;

        return (now.ProcessorTime - before.ProcessorTime) / elapsed * WholeProcessor;
    }

    private sealed record Reading(
        IPluginHostProcess Process,
        TimeSpan ProcessorTime,
        long Timestamp
    );
}
