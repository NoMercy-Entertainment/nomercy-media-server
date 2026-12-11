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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NoMercy.Database;
using NoMercy.MediaProcessing.Jobs;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercyQueue.Core;
using NoMercyQueue.Core.Interfaces;

namespace NoMercy.MediaProcessing.Libraries;

/// <summary>When each library was last queued, kept between the cron worker's scoped runs.</summary>
public sealed class LibraryAutoRefreshState
{
    private readonly ConcurrentDictionary<Ulid, DateTimeOffset> _lastQueued = new();

    internal DateTimeOffset GetOrStart(Ulid id, DateTimeOffset now) =>
        _lastQueued.GetOrAdd(id, now);

    internal void MarkQueued(Ulid id, DateTimeOffset now) => _lastQueued[id] = now;

    internal void Retain(IReadOnlySet<Ulid> ids)
    {
        foreach (Ulid id in _lastQueued.Keys.Where(id => !ids.Contains(id)))
            _lastQueued.TryRemove(id, out _);
    }

    public bool IsTracked(Ulid id) => _lastQueued.ContainsKey(id);
}

/// <summary>
/// Queues the normal library scan for every library whose auto-refresh interval has passed.
/// It re-reads the libraries each minute, so a changed, cleared or deleted library needs no unscheduling.
/// </summary>
public class LibraryAutoRefreshCronJob(
    IDbContextFactory<MediaContext> contextFactory,
    JobDispatcher jobDispatcher,
    LibraryAutoRefreshSettings settings,
    LibraryAutoRefreshState state,
    TimeProvider clock,
    ILogger<LibraryAutoRefreshCronJob> logger
) : ICronJobExecutor
{
    public string CronExpression => new CronExpressionBuilder().EveryMinute();
    public string JobName => "Library Auto Refresh";

    public Task ExecuteAsync(string parameters, CancellationToken cancellationToken = default) =>
        RunAsync(cancellationToken);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        List<(Ulid Id, int Interval)> libraries;
        try
        {
            await using MediaContext context = await contextFactory.CreateDbContextAsync(
                cancellationToken
            );
            libraries = (
                await context
                    .Libraries.AsNoTracking()
                    .Select(library => new { library.Id, library.AutoRefreshInterval })
                    .ToListAsync(cancellationToken)
            )
                .Select(library => (library.Id, library.AutoRefreshInterval))
                .ToList();
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(
                ex,
                "Library auto-refresh could not read the libraries; no scans queued"
            );
            return;
        }

        DateTimeOffset now = clock.GetUtcNow();
        HashSet<Ulid> scheduled = [];

        foreach ((Ulid id, int stored) in libraries)
        {
            TimeSpan? interval = settings.Resolve(stored);
            if (interval is null)
                continue;

            scheduled.Add(id);
            if (now - state.GetOrStart(id, now) < interval)
                continue;

            // Mark first: a failing dispatch retries after a full interval, not every minute.
            state.MarkQueued(id, now);
            try
            {
                jobDispatcher.DispatchJob<LibraryScanJob>(id, announce: false);
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex,
                    "Library auto-refresh could not queue a scan for {LibraryId}",
                    id
                );
            }
        }

        state.Retain(scheduled);
    }
}
