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
using NoMercy.Database.Segments;

namespace NoMercy.Database.Queries.Segments;

public static class SegmentBatchQueries
{
    public static Task<List<ContentSegment>> ForMediaAsync(
        this MediaContext context,
        IReadOnlyList<int> episodeIds,
        IReadOnlyList<int> movieIds,
        CancellationToken ct
    ) => ForMedia(context, episodeIds, movieIds).ToListAsync(ct);

    public static Task<List<int?>> EpisodeIdsFromChaptersAsync(
        this MediaContext context,
        CancellationToken ct
    ) =>
        FromSource(context, ContentSegmentSource.Chapters)
            .Where(segment => segment.EpisodeId != null)
            .Select(segment => segment.EpisodeId)
            .Distinct()
            .ToListAsync(ct);

    public static Task<List<int?>> MovieIdsFromChaptersAsync(
        this MediaContext context,
        CancellationToken ct
    ) =>
        FromSource(context, ContentSegmentSource.Chapters)
            .Where(segment => segment.MovieId != null)
            .Select(segment => segment.MovieId)
            .Distinct()
            .ToListAsync(ct);

    internal static IQueryable<ContentSegment> ForMedia(
        MediaContext context,
        IReadOnlyList<int> episodeIds,
        IReadOnlyList<int> movieIds
    ) =>
        context
            .ContentSegments.AsNoTracking()
            .Where(segment =>
                (segment.EpisodeId != null && episodeIds.Contains(segment.EpisodeId.Value))
                || (segment.MovieId != null && movieIds.Contains(segment.MovieId.Value))
            );

    internal static IQueryable<ContentSegment> FromSource(MediaContext context, string source) =>
        context.ContentSegments.AsNoTracking().Where(segment => segment.Source == source);
}
