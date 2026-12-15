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

using NoMercy.Database;
using NoMercy.MediaProcessing.Files.Fonts;
using NoMercy.MediaProcessing.Jobs;
using NoMercy.NmSystem.Configuration;
using NoMercyQueue;

namespace NoMercy.Service.Workers;

/// <summary>
/// After boot, queues one <see cref="FontManifestRepairJob"/> until the job marks the
/// repair done. Off unless NOMERCY_FONT_REPAIR is set. It never delays server start.
/// </summary>
public class FontManifestRepairStartupService(ILogger<FontManifestRepairStartupService> logger)
    : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (!FontManifestRepairSwitch.IsEnabled || QueueRunner.Current is null)
                return;

            await using AppDbContext db = new();
            if (await FontManifestRepairState.IsDoneAsync(db, cancellationToken))
                return;

            QueueRunner.Current.Dispatcher.Dispatch(new FontManifestRepairJob());
            logger.LogInformation("Font manifest repair job dispatched on startup");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to dispatch font manifest repair on startup; continuing");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
