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
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Models.People;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Images;
using NoMercy.MediaProcessing.Images.Palettes;
using NoMercyQueue;
using NoMercyQueue.Core.Interfaces;
using NoMercyQueue.Core.Progress;
using QueueJobDispatcher = NoMercyQueue.JobDispatcher;

namespace NoMercy.MediaProcessing.Jobs.PaletteJobs;

[Serializable]
public class PaletteBackfillJob : IShouldQueue, IReportsProgress
{
    public string QueueName => "palette";

    private readonly JobProgressHandle _progress = new();

    public void UseProgress(IJobProgress progress) => _progress.Use(progress);

    // Lowest priority so live imports and on-demand requests always drain first.
    public int Priority => PalettePriority.BackfillCoordinator;

    private const int BatchSize = 200;

    // GUID rows already dispatched in this process. Bounds the drain: a row that stays
    // without a palette (no image) is not picked again until the next boot.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<
        Guid,
        byte
    > AttemptedGuids = new();

    // Bumped to re-open the one-shot drain for existing libraries. v2 added
    // "track"; v3 repairs GUID rows skipped by offset paging; v4 repaints rows
    // where a failed image download was stored as a colourless {"poster":{}}.
    public const int CurrentVersion = 4;

    // Entity types and their PK kind (int vs Guid)
    private static readonly string[] IntTypes =
    [
        "movie",
        "tv",
        "season",
        "episode",
        "collection",
        "person",
        "recommendation",
        "similar",
        "image",
    ];

    private static readonly string[] GuidTypes =
    [
        "artist",
        "album",
        "track",
        "playlist",
        "releasegroup",
    ];

    public static IReadOnlyList<string> AllTypes => [.. IntTypes, .. GuidTypes];

    public PaletteBackfillJob() { }

    public async Task Handle()
    {
        await using AppDbContext appDb = new();
        await using MediaContext db = new();

        if (await PaletteBackfillState.IsCompleteAsync(appDb, CancellationToken.None))
            return;

        bool anyDispatched = false;
        int done = 0;
        int total = IntTypes.Length + GuidTypes.Length;

        foreach (string entityType in IntTypes)
        {
            bool dispatched = await ProcessIntTypeAsync(appDb, db, entityType);
            if (dispatched)
                anyDispatched = true;
            _progress.ReportStep(++done, total);
        }

        foreach (string entityType in GuidTypes)
        {
            bool dispatched = await ProcessGuidTypeAsync(db, entityType);
            if (dispatched)
                anyDispatched = true;
            _progress.ReportStep(++done, total);
        }

        if (!anyDispatched)
        {
            await PaletteBackfillState.SetCompleteAsync(appDb, CancellationToken.None);
            return;
        }

        // Re-enqueue self to continue the drain on the next poll cycle.
        QueueRunner.Current?.Dispatcher.Dispatch(
            new PaletteBackfillJob(),
            "palette",
            PalettePriority.BackfillCoordinator
        );
    }

    private static async Task<bool> ProcessIntTypeAsync(
        AppDbContext appDb,
        MediaContext db,
        string entityType
    )
    {
        long cursor = await PaletteBackfillState.GetCursorAsync(
            appDb,
            entityType,
            CancellationToken.None
        );

        List<(int Id, string? Palette)> rows = await GetIntPendingRowsAsync(db, entityType, cursor);
        if (rows.Count == 0)
            return false;

        QueueJobDispatcher? dispatcher = QueueRunner.Current?.Dispatcher;
        if (dispatcher is null)
            return false;

        foreach ((int id, string? _) in rows)
            dispatcher.Dispatch(
                new ColorPaletteJob(entityType, id.ToString()),
                "palette",
                PalettePriority.ForBackfill(entityType)
            );

        long newCursor = rows[^1].Id;
        await PaletteBackfillState.SetCursorAsync(
            appDb,
            entityType,
            newCursor,
            CancellationToken.None
        );

        return rows.Count == BatchSize;
    }

    private static async Task<bool> ProcessGuidTypeAsync(MediaContext db, string entityType)
    {
        List<(Guid Id, string? Palette)> rows = await GetGuidPendingRowsAsync(
            db,
            entityType,
            [.. AttemptedGuids.Keys]
        );
        if (rows.Count == 0)
            return false;

        QueueJobDispatcher? dispatcher = QueueRunner.Current?.Dispatcher;
        if (dispatcher is null)
            return false;

        foreach ((Guid id, string? _) in rows)
        {
            // A row with no image keeps an empty palette after its job ran. Remember the
            // attempt so the next pass skips it instead of re-dispatching it forever.
            AttemptedGuids.TryAdd(id, 0);
            dispatcher.Dispatch(
                new ColorPaletteJob(entityType, id.ToString()),
                "palette",
                PalettePriority.ForBackfill(entityType)
            );
        }

        return rows.Count == BatchSize;
    }

    private static Task<List<(int Id, string? Palette)>> GetIntPendingRowsAsync(
        MediaContext db,
        string entityType,
        long cursor
    ) =>
        entityType switch
        {
            "movie" => PaletteBackfillQueries.PendingIntsAsync<Movie>(db, cursor, BatchSize),
            "tv" => PaletteBackfillQueries.PendingIntsAsync<Tv>(db, cursor, BatchSize),
            "season" => PaletteBackfillQueries.PendingIntsAsync<Season>(db, cursor, BatchSize),
            "episode" => PaletteBackfillQueries.PendingIntsAsync<Episode>(db, cursor, BatchSize),
            "collection" => PaletteBackfillQueries.PendingIntsAsync<Collection>(
                db,
                cursor,
                BatchSize
            ),
            "person" => PaletteBackfillQueries.PendingIntsAsync<Person>(db, cursor, BatchSize),
            "recommendation" => PaletteBackfillQueries.PendingIntsAsync<Recommendation>(
                db,
                cursor,
                BatchSize
            ),
            "similar" => PaletteBackfillQueries.PendingIntsAsync<Similar>(db, cursor, BatchSize),
            "image" => PaletteBackfillQueries.PendingImagesAsync(db, cursor, BatchSize),
            _ => Task.FromResult(new List<(int, string?)>()),
        };

    private static Task<List<(Guid Id, string? Palette)>> GetGuidPendingRowsAsync(
        MediaContext db,
        string entityType,
        ICollection<Guid> skip
    ) =>
        entityType switch
        {
            "artist" => PaletteBackfillQueries.PendingGuidsAsync<Artist>(db, skip, BatchSize),
            "album" => PaletteBackfillQueries.PendingGuidsAsync<Album>(db, skip, BatchSize),
            "track" => PaletteBackfillQueries.PendingGuidsAsync<Track>(db, skip, BatchSize),
            "playlist" => PaletteBackfillQueries.PendingGuidsAsync<Playlist>(db, skip, BatchSize),
            "releasegroup" => PaletteBackfillQueries.PendingGuidsAsync<ReleaseGroup>(
                db,
                skip,
                BatchSize
            ),
            _ => Task.FromResult(new List<(Guid, string?)>()),
        };
}
