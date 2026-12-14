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

/// <summary>One finished encode of the history table.</summary>
public sealed record EncodingHistoryRow(
    Ulid Id,
    string InputPath,
    string ProfileName,
    string EncoderUsed,
    string? GpuUsed,
    double DurationSeconds,
    long InputSizeBytes,
    long OutputSizeBytes,
    double CompressionRatio,
    double AverageSpeed,
    double AverageFps,
    DateTime CreatedAt
);

/// <summary>One encode that stopped short: the renditions it still misses and why.</summary>
public sealed record IncompleteEncodeRow(
    int Id,
    long MediaId,
    string Title,
    string MissingRenditions,
    string? LastError,
    int AttemptsMade,
    DateTime LastSeenAt
);

public sealed class EncodingQueries(IDbContextFactory<MediaContext> contextFactory)
{
    /// <summary>The newest <paramref name="limit"/> encodes, newest first.</summary>
    public async Task<List<EncodingHistoryRow>> History(int limit, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .EncodingHistory.AsNoTracking()
            .OrderByDescending(entry => entry.CreatedAt)
            .ThenByDescending(entry => entry.Id)
            .Take(limit)
            .Select(entry => new EncodingHistoryRow(
                entry.Id,
                entry.InputPath,
                entry.ProfileName,
                entry.EncoderUsed,
                entry.GpuUsed,
                entry.DurationSeconds,
                entry.InputSizeBytes,
                entry.OutputSizeBytes,
                entry.CompressionRatio,
                entry.AverageSpeed,
                entry.AverageFps,
                entry.CreatedAt
            ))
            .ToListAsync(ct);
    }

    /// <summary>The encodes that stopped short, last seen first.</summary>
    public async Task<List<IncompleteEncodeRow>> Incomplete(int limit, CancellationToken ct)
    {
        await using MediaContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .IncompleteEncodes.AsNoTracking()
            .OrderByDescending(row => row.LastSeenAt)
            .ThenBy(row => row.Id)
            .Take(limit)
            .Select(row => new IncompleteEncodeRow(
                row.Id,
                row.MediaId,
                row.Title,
                row.MissingRenditions,
                row.LastError,
                row.AttemptsMade,
                row.LastSeenAt
            ))
            .ToListAsync(ct);
    }
}
