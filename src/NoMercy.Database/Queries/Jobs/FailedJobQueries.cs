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
using NoMercyQueue.Core;

namespace NoMercy.Database.Queries.Jobs;

public static class FailedJobQueries
{
    public static FailedJob? ByHash(QueueContext context, string payloadHash) =>
        context
            .FailedJobs.AsNoTracking()
            .FirstOrDefault(entity => entity.OriginalPayloadHash == payloadHash)
        ?? Unhashed(context)
            .FirstOrDefault(job => QueuePayloadHash.For(job.Payload) == payloadHash);

    private static IEnumerable<FailedJob> Unhashed(QueueContext context) =>
        context.FailedJobs.AsNoTracking().Where(job => job.OriginalPayloadHash == string.Empty);

    public static void Add(QueueContext context, FailedJob entity) =>
        context.FailedJobs.Add(entity);

    public static FailedJob? Find(QueueContext context, long id) => context.FailedJobs.Find(id);

    public static void Remove(QueueContext context, FailedJob entity) =>
        context.FailedJobs.Remove(entity);

    public static IQueryable<FailedJob> Matching(QueueContext context, long? failedJobId)
    {
        IQueryable<FailedJob> query = context.FailedJobs;
        if (failedJobId.HasValue)
            query = query.Where(job => job.Id == failedJobId.Value);
        return query;
    }

    public static bool IsParentFailed(QueueContext context, int parentJobId) =>
        context.FailedJobs.AsNoTracking().Any(job => job.ParentJobId == parentJobId);

    public static Task<int> DeleteBeforeAsync(
        QueueContext context,
        DateTime cutoff,
        CancellationToken cancellationToken
    ) =>
        context
            .FailedJobs.Where(job => job.FailedAt < cutoff)
            .ExecuteDeleteAsync(cancellationToken);
}
