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
using Newtonsoft.Json;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Queries.Segments;
using NoMercy.Database.Segments;
using NoMercy.NmSystem.Domain;

namespace NoMercy.MediaProcessing.Segments;

/// <summary>The newest video file supplies chapters. Missing files clear old chapter segments.</summary>
public class ChapterSegmentRepository(IDbContextFactory<MediaContext> contextFactory)
    : IChapterSegmentRepository
{
    public async Task<List<ChapterSource>> GetEpisodeSourcesAsync(
        IReadOnlyList<int> episodeIds,
        CancellationToken ct
    )
    {
        if (episodeIds.Count == 0)
            return [];

        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        List<StoredChapters> rows = await context.ForEpisodesAsync(episodeIds, ct);

        return BuildSources(rows, episodeIds, forEpisodes: true);
    }

    public async Task<List<ChapterSource>> GetMovieSourcesAsync(
        IReadOnlyList<int> movieIds,
        CancellationToken ct
    )
    {
        if (movieIds.Count == 0)
            return [];

        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        List<StoredChapters> rows = await context.ForMoviesAsync(movieIds, ct);

        return BuildSources(rows, movieIds, forEpisodes: false);
    }

    public async Task<List<int>> GetEpisodeIdsToClassifyAsync(CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        List<int?> withChapters = await context.EpisodeIdsWithChaptersAsync(ct);
        List<int?> withSegments = await context.EpisodeIdsFromChaptersAsync(ct);
        return ClassificationIds(withChapters, withSegments);
    }

    public async Task<List<int>> GetMovieIdsToClassifyAsync(CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        List<int?> withChapters = await context.MovieIdsWithChaptersAsync(ct);
        List<int?> withSegments = await context.MovieIdsFromChaptersAsync(ct);
        return ClassificationIds(withChapters, withSegments);
    }

    public async Task<List<ContentSegment>> GetSegmentsAsync(
        IReadOnlyList<int> episodeIds,
        IReadOnlyList<int> movieIds,
        CancellationToken ct
    )
    {
        if (episodeIds.Count == 0 && movieIds.Count == 0)
            return [];

        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        return await context.ForMediaAsync(episodeIds, movieIds, ct);
    }

    public async Task ApplyAsync(IReadOnlyList<ContentSegmentWritePlan> plans, CancellationToken ct)
    {
        if (plans.All(plan => plan.IsEmpty))
            return;

        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        await context.ApplySegmentPlansAsync(plans, ct);
    }

    private static List<ChapterSource> BuildSources(
        List<StoredChapters> rows,
        IReadOnlyList<int> requestedIds,
        bool forEpisodes
    )
    {
        HashSet<int?> withFiles = [.. rows.Select(row => row.MediaId)];
        return
        [
            .. Newest(rows).Select(row => ToSource(row, forEpisodes)),
            .. requestedIds
                .Where(id => !withFiles.Contains(id))
                .Distinct()
                .Select(id =>
                    forEpisodes switch
                    {
                        true => new ChapterSource(
                            EpisodeId: id,
                            MovieId: null,
                            IsAnime: false,
                            Chapters: []
                        ),
                        false => new ChapterSource(
                            EpisodeId: null,
                            MovieId: id,
                            IsAnime: false,
                            Chapters: []
                        ),
                    }
                ),
        ];
    }

    private static ChapterSource ToSource(StoredChapters row, bool forEpisodes)
    {
        List<ChapterSpan> chapters = ParseChapters(row.ChaptersJson);
        bool fromAnalysis = IsFromAnalysis(row.ChaptersFileJson);
        return forEpisodes switch
        {
            true => new(
                EpisodeId: row.MediaId,
                MovieId: null,
                IsAnime: row.LibraryType == MediaTypes.AnimeMediaType,
                Chapters: chapters,
                FromAnalysis: fromAnalysis
            ),
            false => new(
                EpisodeId: null,
                MovieId: row.MediaId,
                IsAnime: false,
                Chapters: chapters,
                FromAnalysis: fromAnalysis
            ),
        };
    }

    private static IEnumerable<StoredChapters> Newest(List<StoredChapters> rows) =>
        rows.GroupBy(row => row.MediaId)
            .Select(group => group.OrderByDescending(row => row.VideoFileId).First());

    private static List<ChapterSpan> ParseChapters(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return [];

        try
        {
            List<IChapter>? chapters = JsonConvert.DeserializeObject<List<IChapter>>(json);
            return [.. (chapters ?? []).Select(ChapterSpan.FromStored)];
        }
        catch (JsonException)
        {
            // An unreadable list classifies as no chapters, like a missing chapters.vtt.
            return [];
        }
    }

    private static bool IsFromAnalysis(string? chaptersFileJson)
    {
        if (string.IsNullOrWhiteSpace(chaptersFileJson))
            return false;

        try
        {
            return JsonConvert.DeserializeObject<IChapterFile>(chaptersFileJson)?.Source
                == IChapterFile.AnalysisSource;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static List<int> ClassificationIds(List<int?> withChapters, List<int?> withSegments) =>
        [.. withChapters.Union(withSegments).OfType<int>().Order()];
}
