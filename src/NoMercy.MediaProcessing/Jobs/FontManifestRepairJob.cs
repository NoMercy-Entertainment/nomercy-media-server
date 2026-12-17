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
using Microsoft.Extensions.DependencyInjection;
using NoMercy.Database;
using NoMercy.MediaProcessing.Files.Fonts;
using NoMercy.Storage;
using NoMercyQueue;
using NoMercyQueue.Core.Interfaces;
using NoMercyQueue.Core.Progress;
using Serilog.Events;
using Logger = NoMercy.NmSystem.SystemCalls.Logger;

namespace NoMercy.MediaProcessing.Jobs;

/// <summary>
/// Adds the missing "family" key to old fonts.json files. It marks the repair done
/// only when every folder was reachable, so an offline folder is retried on the next boot.
/// </summary>
[Serializable]
public class FontManifestRepairJob : IShouldQueue, IJobStorageInjector, IReportsProgress
{
    public string QueueName => "file";
    public int Priority => 0;

    private readonly JobProgressHandle _progress = new();

    public void UseProgress(IJobProgress progress) => _progress.Use(progress);

    private FontManifestRepair? _repair;

    public void InjectStorageServices(IServiceProvider serviceProvider)
    {
        _repair = new(
            serviceProvider.GetRequiredService<IDbContextFactory<MediaContext>>(),
            serviceProvider.GetRequiredService<IStorageFactory>()
        );
    }

    public async Task Handle()
    {
        if (_repair is null)
            return;

        FontRepairResult result = await _repair.RunAsync();

        Logger.App(
            $"[FontManifestRepair] repaired {result.Repaired} fonts.json file(s), complete: {result.Complete}",
            LogEventLevel.Information
        );

        if (!result.Complete)
            return;

        await using AppDbContext db = new();
        await FontManifestRepairState.MarkDoneAsync(db, CancellationToken.None);
    }
}
