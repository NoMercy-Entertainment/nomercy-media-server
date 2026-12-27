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

using NoMercy.Data.Services;
using NoMercy.Database;
using NoMercy.MediaProcessing.Files.Fonts;
using NoMercyQueue;

namespace NoMercy.Service.Workers;

/// <summary>Runs <see cref="IRootedHostFolderRepair"/> on boot, before any scan reads the rows.</summary>
public class RootedHostFolderRepairStartupService(
    IRootedHostFolderRepair repair,
    ILogger<RootedHostFolderRepairStartupService> logger
) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        // Without a queue the repaired titles could not be read again; the next boot retries.
        if (QueueRunner.Current is null)
            return;

        try
        {
            int repaired = await repair.RunAsync(cancellationToken);
            if (repaired == 0)
                return;

            // The font repair counted these folders as done while it could not see them.
            await using AppDbContext db = new();
            await FontManifestRepairState.ClearDoneAsync(db, cancellationToken);
            logger.LogInformation(
                "Repaired {Count} video files stored without their leading slash; rescans queued",
                repaired
            );
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to repair slashless host folders on startup; continuing");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
