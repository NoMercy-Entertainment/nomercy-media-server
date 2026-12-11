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
}
