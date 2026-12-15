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

namespace NoMercy.Database.Queries.Dashboard;

/// <summary>One video file a person can pick to run an analysis on.</summary>
public sealed record VideoFileRow(
    Ulid Id,
    string Filename,
    string Quality,
    string? Duration,
    int? MovieId,
    int? EpisodeId
);

/// <summary>What the content analysis page reads to let a person pick a file.</summary>
public sealed class VideoFileQueries(IDbContextFactory<MediaContext> contextFactory)
{
    public async Task<List<VideoFileRow>> Files(string? search, int limit, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);
        string term = search?.Trim() ?? string.Empty;

        return await context
            .VideoFiles.AsNoTracking()
            .Where(file => term == string.Empty || file.Filename.Contains(term))
            .OrderBy(file => file.Filename)
            .Take(limit)
            .Select(file => new VideoFileRow(
                file.Id,
                file.Filename,
                file.Quality,
                file.Duration,
                file.MovieId,
                file.EpisodeId
            ))
            .ToListAsync(ct);
    }
}
