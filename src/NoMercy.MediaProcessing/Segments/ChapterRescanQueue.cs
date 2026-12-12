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
using NoMercy.Database;
using NoMercy.MediaProcessing.Jobs;
using NoMercy.MediaProcessing.Jobs.MediaJobs;

namespace NoMercy.MediaProcessing.Segments;

/// <inheritdoc />
public sealed class ChapterRescanQueue(
    IDbContextFactory<MediaContext> contextFactory,
    IJobDispatcher dispatcher
) : IChapterRescanQueue
{
    public async Task QueueAsync(IReadOnlyList<ResolvedSegmentSource> items, CancellationToken ct)
    {
        List<int> episodeIds =
        [
            .. items.Where(i => i.EpisodeId is not null).Select(i => i.EpisodeId!.Value),
        ];
        List<int> movieIds =
        [
            .. items.Where(i => i.MovieId is not null).Select(i => i.MovieId!.Value),
        ];

        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        var shows = await context
            .Episodes.AsNoTracking()
            .Where(e => episodeIds.Contains(e.Id))
            .Select(e => new { e.TvId, e.Tv.LibraryId })
            .Distinct()
            .ToListAsync(ct);
        var movies = await context
            .Movies.AsNoTracking()
            .Where(m => movieIds.Contains(m.Id))
            .Select(m => new { m.Id, m.LibraryId })
            .ToListAsync(ct);

        foreach (var show in shows)
            dispatcher.DispatchJob<FileRescanJob>(show.TvId, show.LibraryId);
        foreach (var movie in movies)
            dispatcher.DispatchJob<FileRescanJob>(movie.Id, movie.LibraryId);
    }
}
