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

namespace NoMercy.Database.Queries.Jobs;

public sealed class JobQueries(IDbContextFactory<QueueContext> contextFactory)
{
    public static Task<List<string>> PayloadsForQueuesAsync(
        QueueContext context,
        IReadOnlyList<string> queues,
        CancellationToken ct
    ) =>
        context
            .QueueJobs.AsNoTracking()
            .Where(job => queues.Contains(job.Queue))
            .Select(job => job.Payload)
            .ToListAsync(ct);

    /// <summary>The jobs a worker holds now, longest running first, at most <paramref name="limit"/>.</summary>
    public async Task<List<RunningJobRow>> Running(int limit, CancellationToken ct)
    {
        await using QueueContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .QueueJobs.AsNoTracking()
            .Where(job => job.ReservedAt != null)
            .OrderBy(job => job.ReservedAt)
            .ThenBy(job => job.Id)
            .Take(limit)
            .Select(job => new RunningJobRow(job.Id, job.Queue, job.ReservedAt!.Value))
            .ToListAsync(ct);
    }

    /// <summary>The jobs of every encoder queue, running first, then by priority; at most <paramref name="limit"/>.</summary>
    public async Task<List<EncoderJobRow>> Encoder(int limit, CancellationToken ct)
    {
        await using QueueContext context = await contextFactory.CreateDbContextAsync(ct);

        return await context
            .QueueJobs.AsNoTracking()
            .Where(job => job.Queue.StartsWith(EncoderQueuePrefix))
            .OrderByDescending(job => job.ReservedAt != null)
            .ThenByDescending(job => job.Priority)
            .ThenBy(job => job.Id)
            .Take(limit)
            .Select(job => new EncoderJobRow(
                job.Id,
                job.Queue,
                job.Priority,
                job.Attempts,
                job.ReservedAt != null,
                job.CreatedAt
            ))
            .ToListAsync(ct);
    }

    private const string EncoderQueuePrefix = "encoder";
}
