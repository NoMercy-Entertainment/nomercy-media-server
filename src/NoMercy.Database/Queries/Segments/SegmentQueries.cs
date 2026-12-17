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
using NoMercy.Database.Models.Media;

namespace NoMercy.Database.Queries.Segments;

/// <summary>Whether a title has intro or credit markers, so the watch page loads segment skip only for it.</summary>
public sealed class SegmentQueries(IDbContextFactory<MediaContext> contextFactory)
{
    public async Task<bool> MovieHasMarkers(int movieId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .ContentSegments.AsNoTracking()
            .AnyAsync(segment => segment.MovieId == movieId, ct);
    }

    public async Task<bool> ShowHasMarkers(int tvId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .ContentSegments.AsNoTracking()
            .AnyAsync(segment => segment.Episode != null && segment.Episode.TvId == tvId, ct);
    }

    /// <summary>One page of every segment, last changed first; a type keeps only that type. The caller keeps the page size above 0.</summary>
    public async Task<List<ContentSegment>> Listed(
        int pageSize,
        int pageIndex,
        ContentSegmentType? type,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await OfType(context, type)
            .OrderByDescending(segment => segment.UpdatedAt)
            .ThenByDescending(segment => segment.Id)
            .Skip(pageIndex * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);
    }

    public async Task<int> Total(ContentSegmentType? type, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await OfType(context, type).CountAsync(ct);
    }

    public async Task<List<ContentSegment>> ForEpisode(int episodeId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await Ordered(
                context.ContentSegments.Where(segment => segment.EpisodeId == episodeId)
            )
            .ToListAsync(ct);
    }

    public async Task<List<ContentSegment>> ForMovie(int movieId, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await Ordered(context.ContentSegments.Where(segment => segment.MovieId == movieId))
            .ToListAsync(ct);
    }

    public async Task<ContentSegment?> ById(Ulid id, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .ContentSegments.AsNoTracking()
            .FirstOrDefaultAsync(segment => segment.Id == id, ct);
    }

    /// <summary>Every row, of any source, of the given episodes in one query.</summary>
    public async Task<List<ContentSegment>> ForEpisodes(
        IReadOnlyList<int> episodeIds,
        CancellationToken ct
    )
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .ContentSegments.AsNoTracking()
            .Where(segment =>
                segment.EpisodeId != null && episodeIds.Contains(segment.EpisodeId.Value)
            )
            .ToListAsync(ct);
    }

    private static IQueryable<ContentSegment> OfType(
        MediaContext context,
        ContentSegmentType? type
    ) =>
        context
            .ContentSegments.AsNoTracking()
            .Where(segment => type == null || segment.SegmentType == type);

    private static IOrderedQueryable<ContentSegment> Ordered(IQueryable<ContentSegment> segments) =>
        segments
            .AsNoTracking()
            .OrderBy(segment => segment.StartSeconds)
            .ThenBy(segment => segment.Id);
}
