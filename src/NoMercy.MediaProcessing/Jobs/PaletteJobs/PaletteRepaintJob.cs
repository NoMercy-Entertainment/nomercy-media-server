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
using NoMercy.Database.Queries.Images;
using NoMercy.MediaProcessing.Images.Palettes;
using NoMercyQueue;
using NoMercyQueue.Core.Interfaces;
using QueueJobDispatcher = NoMercyQueue.JobDispatcher;

namespace NoMercy.MediaProcessing.Jobs.PaletteJobs;

/// <summary>
/// Paints the whole library once more after the way a main color is picked has changed.
/// It remembers how far it is, so a restart goes on from there.</summary>
[Serializable]
public class PaletteRepaintJob : IShouldQueue
{
    // Raise it when the picked colors change again: every library is then painted once more.
    private const int ColorVersion = 1;
    private const int BatchSize = 200;
    private const string DoneKey = "palette_repaint_done";

    public string QueueName => "palette";

    public int Priority => PalettePriority.BackfillCoordinator;

    // The queue drops a payload it still holds, so every round has its own number.
    public int Round { get; set; }

    public static async Task<bool> IsNeededAsync(AppDbContext appDb, CancellationToken ct) =>
        await PaletteBackfillState.GetNumberAsync(appDb, DoneKey, ct) < ColorVersion;

    public async Task Handle()
    {
        if (QueueRunner.Current?.Dispatcher is not { } dispatcher)
            return;

        await using AppDbContext appDb = new();
        await using MediaContext db = new();

        foreach (string entityType in PaletteRepaintQueries.Types)
        {
            if (!await QueuePageAsync(appDb, db, dispatcher, entityType))
                continue;

            dispatcher.Dispatch(
                new PaletteRepaintJob { Round = Round + 1 },
                "palette",
                PalettePriority.BackfillCoordinator
            );
            return;
        }

        await appDb.SetValueAsync(DoneKey, ColorVersion.ToString());
    }

    private static async Task<bool> QueuePageAsync(
        AppDbContext appDb,
        MediaContext db,
        QueueJobDispatcher dispatcher,
        string entityType
    )
    {
        string offsetKey = $"palette_repaint_v{ColorVersion}_{entityType}";
        long offset = await PaletteBackfillState.GetNumberAsync(
            appDb,
            offsetKey,
            CancellationToken.None
        );

        List<string> ids = await PaletteRepaintQueries.PageAsync(db, entityType, offset, BatchSize);
        if (ids.Count == 0)
            return false;

        foreach (string id in ids)
            dispatcher.Dispatch(
                new ColorPaletteJob(entityType, id) { Repaint = true },
                "palette",
                PalettePriority.ForBackfill(entityType)
            );

        await appDb.SetValueAsync(offsetKey, (offset + ids.Count).ToString());
        return true;
    }
}
