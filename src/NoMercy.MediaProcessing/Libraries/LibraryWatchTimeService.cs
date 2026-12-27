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

using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace NoMercy.MediaProcessing.Libraries;

/// <summary>Stores the watched-until time while the server runs and at a clean stop.</summary>
public sealed class LibraryWatchTimeService(
    LibraryWatchProgress progress,
    LibraryWatchTime watchTime,
    ILogger<LibraryWatchTimeService> logger,
    TimeProvider? clock = null
) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await progress.Ready.WaitAsync(stoppingToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        using PeriodicTimer timer = new(watchTime.Heartbeat, clock ?? TimeProvider.System);
        try
        {
            do Record();
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            Record();
        }
    }

    private void Record()
    {
        try
        {
            watchTime.Record();
        }
        catch (Exception exception) when (exception is DbException or DbUpdateException)
        {
            logger.LogWarning(exception, "Could not store when the libraries were last watched");
        }
    }
}
