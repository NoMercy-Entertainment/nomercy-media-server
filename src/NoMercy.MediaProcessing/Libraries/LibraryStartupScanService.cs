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

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using NoMercy.Database;
using NoMercy.MediaProcessing.Jobs;
using NoMercy.MediaProcessing.Jobs.MediaJobs;

namespace NoMercy.MediaProcessing.Libraries;

/// <summary>
/// Scans every library once after the server has started, for title and album folders the
/// library does not know. Other changes wait for a full scan. It keeps no state and no timer.
/// </summary>
public sealed class LibraryStartupScanService(
    IHostApplicationLifetime lifetime,
    IDbContextFactory<MediaContext> contextFactory,
    JobDispatcher jobDispatcher,
    ILogger<LibraryStartupScanService> logger
) : BackgroundService
{
    internal static readonly TimeSpan InitialGrace = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await WaitForApplicationStartedAsync(stoppingToken);
            await Task.Delay(InitialGrace, stoppingToken);
            await DispatchScansAsync(stoppingToken);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            logger.LogError(ex, "Startup scan of the libraries failed");
        }
    }

    internal async Task DispatchScansAsync(CancellationToken cancellationToken)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(
            cancellationToken
        );
        List<Ulid> libraryIds = await context
            .Libraries.AsNoTracking()
            .Select(library => library.Id)
            .ToListAsync(cancellationToken);

        foreach (Ulid libraryId in libraryIds)
            // This overload never announces the scan to clients.
            jobDispatcher.DispatchJob(
                new LibraryScanJob { LibraryId = libraryId, NewItemsOnly = true }
            );

        logger.LogInformation("Queued a startup scan for {Count} library(ies)", libraryIds.Count);
    }

    private async Task WaitForApplicationStartedAsync(CancellationToken cancellationToken)
    {
        if (lifetime.ApplicationStarted.IsCancellationRequested)
            return;

        TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using CancellationTokenRegistration startedRegistration =
            lifetime.ApplicationStarted.Register(() => started.TrySetResult());
        await using CancellationTokenRegistration cancelRegistration = cancellationToken.Register(
            () =>
                started.TrySetCanceled(cancellationToken)
        );
        await started.Task;
    }
}
