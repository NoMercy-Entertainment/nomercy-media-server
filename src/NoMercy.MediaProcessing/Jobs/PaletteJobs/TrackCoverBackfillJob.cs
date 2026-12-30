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
using NoMercy.Database.Queries.Music;
using NoMercy.MediaProcessing.Images.Palettes;
using NoMercyQueue;
using NoMercyQueue.Core.Interfaces;
using NoMercyQueue.Core.Progress;

namespace NoMercy.MediaProcessing.Jobs.PaletteJobs;

/// <summary>
/// One-shot, self-continuing repair that copies an album's cover onto any track
/// that has none of its own. A track palette is derived from the album cover, so
/// the displayed cover must match — otherwise a track renders album colours over a
/// blank tile. Cover is a cheap string copy (no image decode), so this drains in
/// large batches on the low-priority palette queue and stops when none remain.
/// </summary>
[Serializable]
public class TrackCoverBackfillJob : IShouldQueue, IReportsProgress
{
    private readonly JobProgressHandle _progress = new();

    public void UseProgress(IJobProgress progress) => _progress.Use(progress);

    public string QueueName => "palette";

    public int Priority => PalettePriority.BackfillCoordinator;

    private const int BatchSize = 500;

    public TrackCoverBackfillJob() { }

    public async Task Handle()
    {
        await using MediaContext db = new();

        List<TrackAlbumCover> pairs = await TrackCoverBackfillQueries.PendingAsync(db, BatchSize);

        if (pairs.Count == 0)
            return;

        int done = 0;
        foreach (TrackAlbumCover pair in pairs)
        {
            await TrackCoverBackfillQueries.CopyIfMissingAsync(db, pair);
            _progress.ReportStep(++done, pairs.Count);
        }

        // The pending filter shrinks every pass, so re-enqueueing self terminates
        // once all null covers are filled.
        QueueRunner.Current?.Dispatcher.Dispatch(
            new TrackCoverBackfillJob(),
            "palette",
            PalettePriority.BackfillCoordinator
        );
    }
}
