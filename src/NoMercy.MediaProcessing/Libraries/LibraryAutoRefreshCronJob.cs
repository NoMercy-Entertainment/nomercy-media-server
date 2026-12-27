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
using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NoMercy.Database;
using NoMercy.MediaProcessing.Jobs;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercyQueue.Core;
using NoMercyQueue.Core.Interfaces;

namespace NoMercy.MediaProcessing.Libraries;

/// <summary>Scan times per library, stored so a restart does not lose them.</summary>
public sealed class LibraryAutoRefreshState(IConfigurationStore configurationStore)
{
    public const string LastFullScanKeyPrefix = "library.auto_refresh.last_full_scan.";
    public const string LastCompleteScanKeyPrefix = "library.scan.last_complete.";
    public const string ScanMarginMinutesKey = "library.scan.margin_minutes";

    // A NAS stamps folders with its own clock.
    public const int DefaultScanMarginMinutes = 10;

    private readonly ConcurrentDictionary<Ulid, DateTimeOffset> _lastQueued = new();

    // After a restart the interval counts from the start, or every daily start would scan it all.
    // A library that went the longest interval without a full scan gets one after the start delay.
    internal DateTimeOffset GetOrStart(
        Ulid id,
        DateTimeOffset now,
        TimeSpan interval,
        LibraryAutoRefreshSettings settings
    )
    {
        if (_lastQueued.TryGetValue(id, out DateTimeOffset queued))
            return queued;

        if (
            DateTimeOffset.TryParse(
                configurationStore.GetValue(LastFullScanKeyPrefix + id),
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out DateTimeOffset stored
            )
        )
        {
            bool isOverdue = now - stored >= TimeSpan.FromMinutes(settings.MaxMinutes);
            return _lastQueued.GetOrAdd(id, isOverdue ? now - interval + settings.StartDelay : now);
        }

        RecordFullScan(id, now);
        return now;
    }

    // Kept in memory only: a scan that could not be queued is not a scan.
    internal void Postpone(Ulid id, DateTimeOffset now) => _lastQueued[id] = now;

    internal void RecordFullScan(Ulid id, DateTimeOffset now)
    {
        _lastQueued[id] = now;
        configurationStore.SetValue(
            LastFullScanKeyPrefix + id,
            now.UtcDateTime.ToString("O", CultureInfo.InvariantCulture)
        );
    }

    // Null when no scan ever listed every folder: the next one has to open them all.
    internal DateTime? ChangesSince(Ulid id)
    {
        if (
            !DateTime.TryParse(
                configurationStore.GetValue(LastCompleteScanKeyPrefix + id),
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out DateTime lastComplete
            )
        )
            return null;

        bool isSet =
            int.TryParse(configurationStore.GetValue(ScanMarginMinutesKey), out int minutes)
            && minutes >= 1;
        return lastComplete.AddMinutes(-(isSet ? minutes : DefaultScanMarginMinutes));
    }

    internal void RecordCompleteScan(Ulid id, DateTimeOffset startedAt) =>
        configurationStore.SetValue(
            LastCompleteScanKeyPrefix + id,
            startedAt.UtcDateTime.ToString("O", CultureInfo.InvariantCulture)
        );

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
            if (settings.Resolve(stored) is not { } interval)
                continue;

            scheduled.Add(id);
            if (now - state.GetOrStart(id, now, interval, settings) < interval)
                continue;

            // Postpone first: a failing dispatch retries after a full interval, not every minute.
            state.Postpone(id, now);
            try
            {
                jobDispatcher.DispatchJob<LibraryScanJob>(id, announce: false);
                state.RecordFullScan(id, now);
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
