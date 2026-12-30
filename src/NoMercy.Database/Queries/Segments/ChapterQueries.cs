// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using Microsoft.EntityFrameworkCore;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Shared;
using NoMercy.Database.Segments;

namespace NoMercy.Database.Queries.Segments;

public static class ChapterQueries
{
    private const string EmptyJsonValue = "null";
    private const string EmptyJsonList = "[]";

    public static bool IsMissing(string? stored) =>
        string.IsNullOrWhiteSpace(stored) || stored == EmptyJsonValue || stored == EmptyJsonList;

    public static Task<List<StoredChapters>> ForEpisodesAsync(
        this MediaContext context,
        IReadOnlyList<int> episodeIds,
        CancellationToken ct
    ) =>
        context
            .VideoFiles.AsNoTracking()
            .ForEpisodeIds(episodeIds)
            .Select(file => new StoredChapters
            {
                VideoFileId = file.Id,
                MediaId = file.EpisodeId,
                ChaptersJson = EF.Property<Metadata>(file, nameof(VideoFile.Metadata))._chapters,
                LibraryType = EF.Property<Episode>(file, nameof(VideoFile.Episode)).Tv.Library.Type,
                ChaptersFileJson = EF.Property<Metadata>(
                    file,
                    nameof(VideoFile.Metadata)
                )._chapters_file,
            })
            .ToListAsync(ct);

    public static Task<List<StoredChapters>> ForMoviesAsync(
        this MediaContext context,
        IReadOnlyList<int> movieIds,
        CancellationToken ct
    ) =>
        context
            .VideoFiles.AsNoTracking()
            .Where(file => file.MovieId != null && movieIds.Contains(file.MovieId.Value))
            .Select(file => new StoredChapters
            {
                VideoFileId = file.Id,
                MediaId = file.MovieId,
                ChaptersJson = EF.Property<Metadata>(file, nameof(VideoFile.Metadata))._chapters,
                ChaptersFileJson = EF.Property<Metadata>(
                    file,
                    nameof(VideoFile.Metadata)
                )._chapters_file,
            })
            .ToListAsync(ct);

    public static Task<List<int?>> EpisodeIdsWithChaptersAsync(
        this MediaContext context,
        CancellationToken ct
    ) =>
        WithChapters(context)
            .Where(file => file.EpisodeId != null)
            .Select(file => file.EpisodeId)
            .Distinct()
            .ToListAsync(ct);

    public static Task<List<int?>> MovieIdsWithChaptersAsync(
        this MediaContext context,
        CancellationToken ct
    ) =>
        WithChapters(context)
            .Where(file => file.MovieId != null)
            .Select(file => file.MovieId)
            .Distinct()
            .ToListAsync(ct);

    public static Task<List<AnalyzedFileChapters>> ForAnalyzedEpisodesAsync(
        this MediaContext context,
        CancellationToken ct
    )
    {
        IQueryable<ContentSegment> analysis = AnalysisSegments(context);
        return context
            .VideoFiles.AsNoTracking()
            .Where(file =>
                file.EpisodeId != null
                && analysis.Any(segment => segment.EpisodeId == file.EpisodeId)
            )
            .Select(file => new AnalyzedFileChapters(
                EF.Property<Episode>(file, nameof(VideoFile.Episode)).SeasonId,
                EF.Property<Metadata>(file, nameof(VideoFile.Metadata))._chapters
            ))
            .ToListAsync(ct);
    }

    public static Task<List<AnalyzedFileChapters>> ForAnalyzedMoviesAsync(
        this MediaContext context,
        CancellationToken ct
    )
    {
        IQueryable<ContentSegment> analysis = AnalysisSegments(context);
        return context
            .VideoFiles.AsNoTracking()
            .Where(file =>
                file.MovieId != null && analysis.Any(segment => segment.MovieId == file.MovieId)
            )
            .Select(file => new AnalyzedFileChapters(
                file.MovieId,
                EF.Property<Metadata>(file, nameof(VideoFile.Metadata))._chapters
            ))
            .ToListAsync(ct);
    }

    private static IQueryable<ContentSegment> AnalysisSegments(MediaContext context) =>
        SegmentBatchQueries.FromSource(context, ContentSegmentSource.Analysis);

    private static IQueryable<VideoFile> WithChapters(MediaContext context) =>
        context
            .VideoFiles.AsNoTracking()
            .Where(file =>
                file.Metadata != null
                && file.Metadata._chapters != null
                && file.Metadata._chapters != EmptyJsonValue
                && file.Metadata._chapters != EmptyJsonList
            );
}
