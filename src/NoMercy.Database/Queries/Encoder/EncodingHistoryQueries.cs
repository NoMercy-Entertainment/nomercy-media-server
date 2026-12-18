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

namespace NoMercy.Database.Queries.Encoder;

/// <summary>The encoding history the dashboard reads, paginated, and its summary card.</summary>
public sealed class EncodingHistoryQueries(IDbContextFactory<MediaContext> contextFactory)
{
    public async Task<List<EncodingHistory>> GetRecentAsync(int pageSize = 50, int pageIndex = 0)
    {
        if (pageSize <= 0)
            pageSize = 50;
        if (pageIndex < 0)
            pageIndex = 0;

        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        return await context
            .EncodingHistory.AsNoTracking()
            .OrderByDescending(h => h.CreatedAt)
            .ThenByDescending(h => h.Id)
            .Skip(pageIndex * pageSize)
            .Take(pageSize)
            .ToListAsync();
    }

    public async Task<int> GetTotalCountAsync()
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        return await context.EncodingHistory.CountAsync();
    }

    public async Task<EncodingHistory?> GetByIdAsync(Ulid id)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        return await context.EncodingHistory.AsNoTracking().FirstOrDefaultAsync(h => h.Id == id);
    }

    /// <summary>
    /// Aggregated stats for the dashboard summary card — total rows,
    /// bytes in / out, average speed, average compression ratio, average
    /// fps. Computed in one SQL round-trip so the dashboard stays snappy
    /// even with tens of thousands of history rows.
    /// </summary>
    public async Task<EncodingHistoryStats> GetAggregateStatsAsync()
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync();

        var raw = await context
            .EncodingHistory.GroupBy(_ => 1)
            .Select(g => new
            {
                TotalEncodes = g.Count(),
                TotalInputBytes = g.Sum(h => h.InputSizeBytes),
                TotalOutputBytes = g.Sum(h => h.OutputSizeBytes),
                AverageSpeed = g.Average(h => h.AverageSpeed),
                AverageCompressionRatio = g.Average(h => h.CompressionRatio),
                AverageFps = g.Average(h => h.AverageFps),
            })
            .FirstOrDefaultAsync();

        return raw switch
        {
            null => new(0, 0, 0, 0, 0, 0),
            _ => new EncodingHistoryStats(
                TotalEncodes: raw.TotalEncodes,
                TotalInputBytes: raw.TotalInputBytes,
                TotalOutputBytes: raw.TotalOutputBytes,
                AverageSpeed: raw.AverageSpeed,
                AverageCompressionRatio: raw.AverageCompressionRatio,
                AverageFps: raw.AverageFps
            ),
        };
    }
}
