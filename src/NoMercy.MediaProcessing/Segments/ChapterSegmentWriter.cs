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
using Microsoft.Extensions.Logging;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Segments;

namespace NoMercy.MediaProcessing.Segments;

public class ChapterSegmentWriter(
    IChapterSegmentRepository repository,
    IChapterSegmentClassifier classifier,
    ILogger<ChapterSegmentWriter> logger
) : IChapterSegmentWriter
{
    private const int BatchSize = 200;

    public async Task<int> ClassifyEpisodeAsync(int episodeId, CancellationToken ct) =>
        await WriteAsync(await repository.GetEpisodeSourcesAsync([episodeId], ct), ct);

    public async Task<int> ClassifyMovieAsync(int movieId, CancellationToken ct) =>
        await WriteAsync(await repository.GetMovieSourcesAsync([movieId], ct), ct);

    public async Task<int> ClassifyAllAsync(CancellationToken ct)
    {
        int changed = 0;

        List<int> episodeIds = await repository.GetEpisodeIdsToClassifyAsync(ct);
        foreach (int[] batch in episodeIds.Chunk(BatchSize))
            changed += await WriteBatchAsync(
                batch,
                "episode",
                repository.GetEpisodeSourcesAsync,
                ct
            );

        List<int> movieIds = await repository.GetMovieIdsToClassifyAsync(ct);
        foreach (int[] batch in movieIds.Chunk(BatchSize))
            changed += await WriteBatchAsync(batch, "movie", repository.GetMovieSourcesAsync, ct);

        return changed;
    }

    /// <summary>
    /// One batch is one save. When it fails (another writer deleted a row this
    /// plan removes, for example), the batch's items are retried one at a time
    /// from fresh reads, and an item that still fails is skipped and logged,
    /// so one conflict never ends the sweep.
    /// </summary>
    private async Task<int> WriteBatchAsync(
        int[] ids,
        string kind,
        Func<IReadOnlyList<int>, CancellationToken, Task<List<ChapterSource>>> load,
        CancellationToken ct
    )
    {
        try
        {
            return await WriteAsync(await load(ids, ct), ct);
        }
        catch (DbUpdateException ex)
        {
            logger.LogWarning(
                ex,
                "Chapter segments: a batch of {Count} {Kind}(s) could not be saved; retrying them one at a time",
                ids.Length,
                kind
            );
        }

        int changed = 0;
        foreach (int id in ids)
        {
            try
            {
                changed += await WriteAsync(await load([id], ct), ct);
            }
            catch (DbUpdateException ex)
            {
                logger.LogWarning(
                    ex,
                    "Chapter segments: skipped {Kind} {Id}; the next sweep tries again",
                    kind,
                    id
                );
            }
        }

        return changed;
    }

    private async Task<int> WriteAsync(List<ChapterSource> sources, CancellationToken ct)
    {
        if (sources.Count == 0)
            return 0;

        List<int> episodeIds =
        [
            .. sources.Where(s => s.EpisodeId is not null).Select(s => s.EpisodeId!.Value),
        ];
        List<int> movieIds =
        [
            .. sources.Where(s => s.MovieId is not null).Select(s => s.MovieId!.Value),
        ];
        List<ContentSegment> stored = await repository.GetSegmentsAsync(episodeIds, movieIds, ct);

        List<ContentSegmentWritePlan> plans = [];
        foreach (ChapterSource source in sources)
        {
            List<ContentSegment> existing =
            [
                .. stored.Where(s =>
                    source.EpisodeId switch
                    {
                        not null => s.EpisodeId == source.EpisodeId,
                        _ => s.MovieId == source.MovieId,
                    }
                ),
            ];
            List<ContentSegment> incoming = source.FromAnalysis
                ? []
                :
                [
                    .. classifier
                        .Classify(source.Chapters, source.IsAnime)
                        .Select(found => ToRow(source, found)),
                ];

            ContentSegmentWritePlan plan = ContentSegmentPrecedence.Plan(
                existing,
                incoming,
                ContentSegmentSource.Chapters
            );
            if (!plan.IsEmpty)
                plans.Add(plan);
        }

        await repository.ApplyAsync(plans, ct);
        return plans.Count;
    }

    private static ContentSegment ToRow(ChapterSource source, ClassifiedChapterSegment found) =>
        new()
        {
            EpisodeId = source.EpisodeId,
            MovieId = source.MovieId,
            SegmentType = found.Type,
            StartSeconds = found.StartSeconds,
            EndSeconds = found.EndSeconds,
            Source = ContentSegmentSource.Chapters,
            Confidence = found.Confidence,
        };
}
