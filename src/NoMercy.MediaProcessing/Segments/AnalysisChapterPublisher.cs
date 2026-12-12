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

using Microsoft.Extensions.Logging;
using NoMercy.Database.Models.Media;
using NoMercy.Encoder.Analysis;
using NoMercy.Encoder.BuildingBlocks;
using NoMercy.Encoder.PostProcess;
using NoMercy.MediaProcessing.Files;
using NoMercy.Storage;

namespace NoMercy.MediaProcessing.Segments;

/// <inheritdoc />
public sealed class AnalysisChapterPublisher(
    ISegmentSourceResolver resolver,
    IChapterSegmentRepository segments,
    Func<IStorage, IChapterWriter> writerFor,
    IChapterRescanQueue rescan,
    ILogger<AnalysisChapterPublisher> logger
) : IAnalysisChapterPublisher
{
    private const string ChaptersFile = "chapters.vtt";

    public async Task<int> PublishSeasonAsync(int seasonId, CancellationToken ct) =>
        await PublishAsync(await resolver.ResolveSeasonAsync(seasonId, ct), false, ct);

    public async Task<int> PublishMovieAsync(int movieId, CancellationToken ct) =>
        await resolver.ResolveMovieAsync(movieId, ct) is { } source
            ? await PublishAsync([source], false, ct)
            : 0;

    public Task<int> PublishAsync(
        IReadOnlyList<ResolvedSegmentSource> sources,
        CancellationToken ct
    ) => PublishAsync(sources, true, ct);

    private async Task<int> PublishAsync(
        IReadOnlyList<ResolvedSegmentSource> sources,
        bool queueRescan,
        CancellationToken ct
    )
    {
        List<ResolvedSegmentSource> usable =
        [
            .. sources.Where(s => s.ItemFolder is not null && s.DurationSeconds is > 0),
        ];
        if (usable.Count == 0)
            return 0;

        List<ContentSegment> stored = await segments.GetSegmentsAsync(
            [.. usable.Where(s => s.EpisodeId is not null).Select(s => s.EpisodeId!.Value)],
            [.. usable.Where(s => s.MovieId is not null).Select(s => s.MovieId!.Value)],
            ct
        );

        List<ResolvedSegmentSource> written = [];
        foreach (ResolvedSegmentSource source in usable)
        {
            ct.ThrowIfCancellationRequested();
            List<ContentSegment> own =
            [
                .. stored.Where(s =>
                    source.EpisodeId is not null
                        ? s.EpisodeId == source.EpisodeId
                        : s.MovieId == source.MovieId
                ),
            ];
            List<ChapterInfo> chapters = AnalysisChapters.Build(
                source.DurationSeconds!.Value,
                own,
                source.MovieId is not null
            );
            if (chapters.Count == 0)
                continue;

            IStorage storage = source.Source.Storage;
            string path = storage.CombinePath(source.ItemFolder!, ChaptersFile);
            if (storage.Exists(path))
            {
                string existing = await storage.ReadAllTextAsync(path, ct);
                bool fromAnalysis = ChapterFileMark.IsFromAnalysis(existing);
                if (!fromAnalysis && !FileManager.IsUnnamedChaptersVtt(existing))
                {
                    logger.LogDebug("Chapters: {Path} came from the source file, kept", path);
                    continue;
                }

                if (fromAnalysis && SameChapters(existing, chapters))
                    continue;
            }

            await writerFor(storage).WriteAnalysisChaptersAsync(source.ItemFolder!, chapters, ct);
            written.Add(source);
        }

        if (queueRescan && written.Count > 0)
            await rescan.QueueAsync(written, ct);
        return written.Count;
    }

    private static bool SameChapters(string existing, List<ChapterInfo> chapters)
    {
        List<IChapter> parsed = FileManager.ParseChaptersVtt(existing);
        return parsed.Count == chapters.Count
            && parsed
                .Zip(chapters)
                .All(p =>
                    p.First.StartTime == (int)p.Second.Start.TotalMilliseconds
                    && p.First.EndTime == (int)p.Second.End.TotalMilliseconds
                    && p.First.Title == p.Second.Title
                );
    }
}
