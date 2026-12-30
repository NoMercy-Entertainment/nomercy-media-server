// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using NoMercyQueue.Core;

namespace NoMercy.Database.Queries.Jobs;

public static class QueueTaskQueries
{
    private static readonly Expression<Func<QueueJob, bool>> IsEncoderFamilyJob = job =>
        job.Queue == QueueNames.Encoder
        || (job.Queue == QueueNames.EncoderCpu && job.Payload.Contains("MusicEncodeJob"));

    public static Task<List<QueueJob>> RecentAsync(
        QueueContext context,
        int limit,
        CancellationToken cancellationToken
    ) =>
        context
            .QueueJobs.AsNoTracking()
            .OrderByDescending(job => job.Priority)
            .ThenBy(job => job.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);

    public static Task<List<int>> EncoderPrioritiesAsync(
        QueueContext context,
        CancellationToken cancellationToken
    ) =>
        Encoders(context)
            .Select(job => job.Priority)
            .Distinct()
            .OrderByDescending(priority => priority)
            .ToListAsync(cancellationToken);

    public static Task<List<QueueJob>> EncoderPageAsync(
        QueueContext context,
        int priority,
        int limit,
        CancellationToken cancellationToken
    ) =>
        Encoders(context)
            .Where(job => job.Priority == priority)
            .OrderBy(job => job.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);

    public static Task<List<QueueJob>> RunningEncodersAsync(
        QueueContext context,
        int limit,
        CancellationToken cancellationToken
    ) =>
        Encoders(context)
            .Where(job => job.ReservedAt != null)
            .OrderBy(job => job.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);

    public static Task<bool> HasQueueAsync(
        QueueContext context,
        string queueName,
        CancellationToken cancellationToken
    ) =>
        context.QueueJobs.AsNoTracking().AnyAsync(job => job.Queue == queueName, cancellationToken);

    public static Task<List<QueueJob>> ByQueueAsync(
        QueueContext context,
        string queueName,
        CancellationToken cancellationToken
    ) =>
        OrderedAsync(
            context.QueueJobs.AsNoTracking().Where(job => job.Queue == queueName),
            cancellationToken
        );

    public static Task<List<QueueJob>> TrackedAsync(
        QueueContext context,
        List<int> ids,
        CancellationToken cancellationToken
    ) => context.QueueJobs.Where(job => ids.Contains(job.Id)).ToListAsync(cancellationToken);

    public static Task<List<FailedJob>> FailuresAsync(
        QueueContext context,
        CancellationToken cancellationToken
    ) =>
        context
            .FailedJobs.AsNoTracking()
            .OrderByDescending(job => job.FailedAt)
            .ToListAsync(cancellationToken);

    public static Task<FailedJob?> FailureAsync(
        QueueContext context,
        long id,
        CancellationToken cancellationToken
    ) =>
        context
            .FailedJobs.AsNoTracking()
            .FirstOrDefaultAsync(job => job.Id == id, cancellationToken);

    public static Task<QueueJob?> ByIdAsync(
        QueueContext context,
        int id,
        CancellationToken cancellationToken
    ) => context.QueueJobs.FirstOrDefaultAsync(job => job.Id == id, cancellationToken);

    public static Task<int> EncoderDepthAsync(
        QueueContext context,
        CancellationToken cancellationToken
    ) => Encoders(context).CountAsync(cancellationToken);

    public static Task<List<QueueJob>> EncoderQueueAsync(
        QueueContext context,
        CancellationToken cancellationToken
    ) => OrderedAsync(Encoders(context), cancellationToken);

    private static Task<List<QueueJob>> OrderedAsync(
        IQueryable<QueueJob> jobs,
        CancellationToken cancellationToken
    ) =>
        jobs.OrderByDescending(job => job.Priority)
            .ThenBy(job => job.CreatedAt)
            .ThenBy(job => job.Id)
            .ToListAsync(cancellationToken);

    public static Task<int> CountAsync(QueueContext context, CancellationToken cancellationToken) =>
        context.QueueJobs.AsNoTracking().CountAsync(cancellationToken);

    public static Task<int> FailureCountAsync(
        QueueContext context,
        CancellationToken cancellationToken
    ) => context.FailedJobs.AsNoTracking().CountAsync(cancellationToken);

    private static IQueryable<QueueJob> Encoders(QueueContext context) =>
        context.QueueJobs.AsNoTracking().Where(IsEncoderFamilyJob);
}
