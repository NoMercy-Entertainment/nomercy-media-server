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

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using NoMercy.Realtime.Resync;
using NoMercy.Realtime.Rooms;
using NoMercy.Rune.Engine;
using NoMercyQueue.Core.Progress;

namespace NoMercy.Realtime.Jobs;

/// <summary>Sends every job report to the room of its job, in the order the jobs reported.</summary>
public sealed class JobProgressPump(
    JobProgressChannel channel,
    IRealtimePublisher publisher,
    VersionStore versions,
    ILogger<JobProgressPump> logger,
    IEnumerable<IJobListWatcher> listWatchers
) : BackgroundService
{
    public const string Event = "JobProgress";

    private static readonly JsonSerializer Wire = CreateWire();

    // Only the one reader of the channel touches this set.
    private readonly HashSet<int> _running = [];

    public async Task SendAsync(JobProgress progress)
    {
        string room = RoomNames.Job(progress.JobId);
        await publisher.ToRoom(room, Event, JToken.FromObject(progress, Wire));

        // Job ids never come back, so an ended job's history would only grow; a late client loads again.
        if (progress.State is not JobState.Running)
            versions.Forget(room);

        if (StartsOrEnds(progress))
            foreach (IJobListWatcher watcher in listWatchers)
                await watcher.JobListChanged();
    }

    // The first report of a job is its start; an end counts even when its start was missed.
    private bool StartsOrEnds(JobProgress progress)
    {
        if (progress.State is JobState.Running)
            return _running.Add(progress.JobId);

        _running.Remove(progress.JobId);
        return true;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (JobProgress progress in channel.Reader.ReadAllAsync(stoppingToken))
            await SendOneAsync(progress);
    }

    // The boundary of the pump: one failed send must not stop the reports after it.
    internal async Task SendOneAsync(JobProgress progress)
    {
        try
        {
            await SendAsync(progress);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Progress of job {JobId} was not sent", progress.JobId);
            // A lost report leaves a gap, so a returning client loads the job again.
            versions.Forget(RoomNames.Job(progress.JobId));
        }
    }

    private static JsonSerializer CreateWire()
    {
        JsonSerializer wire = JsonSerializer.Create(RuneJson.Settings);
        wire.Converters.Add(new StringEnumConverter(new CamelCaseNamingStrategy()));
        return wire;
    }
}
