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
using NoMercyQueue.Core.Models;

namespace NoMercy.Database.Queries.Jobs;

public static class QueueJobQueries
{
    public static readonly Func<
        QueueContext,
        byte,
        string,
        long?,
        DateTime,
        QueueJob?
    > ReserveJobQuery = EF.CompileQuery(
        (
            QueueContext queueContext,
            byte maxAttempts,
            string name,
            long? currentJobId,
            DateTime now
        ) =>
            queueContext
                .QueueJobs.Where(job =>
                    job.ReservedAt == null && job.Attempts < maxAttempts && job.AvailableAt <= now
                )
                .Where(job => currentJobId == null)
                .Where(job => job.Queue == name)
                .OrderByDescending(job => job.Priority)
                .ThenByDescending(job => job.Interruptions)
                .ThenBy(job => job.Id)
                .FirstOrDefault()
    );

    public static readonly Func<QueueContext, string, string, bool> ExistsQuery = EF.CompileQuery(
        (QueueContext queueContext, string payloadHash, string payloadString) =>
            queueContext.QueueJobs.Any(queueJob =>
                queueJob.PayloadHash == payloadHash && queueJob.Payload == payloadString
            )
    );

    public static int DropLegacyEncoderTasks(QueueContext context) =>
        context.QueueJobs.Where(job => job.Queue == QueueNames.EncoderTask).ExecuteDelete();

    public static void Add(QueueContext context, QueueJob entity) => context.QueueJobs.Add(entity);

    public static QueueJob? Find(QueueContext context, int id) => context.QueueJobs.Find(id);

    public static void Remove(QueueContext context, QueueJob entity) =>
        context.QueueJobs.Remove(entity);

    public static void RemoveOrAttach(QueueContext context, QueueJobModel job)
    {
        QueueJob? entity = Find(context, job.Id);
        if (entity is null)
        {
            entity = new()
            {
                Id = job.Id,
                Payload = job.Payload,
                Queue = job.Queue,
            };
            context.QueueJobs.Attach(entity);
        }
        Remove(context, entity);
    }

    public static QueueJob? First(QueueContext context) =>
        context
            .QueueJobs.OrderByDescending(job => job.Priority)
            .ThenBy(job => job.Id)
            .FirstOrDefault();

    public static QueueJob? ByHash(QueueContext context, string payloadHash) =>
        context
            .QueueJobs.AsNoTracking()
            .FirstOrDefault(entity => entity.OriginalPayloadHash == payloadHash)
        ?? context
            .QueueJobs.AsNoTracking()
            .FirstOrDefault(entity => entity.PayloadHash == payloadHash);

    public static IQueryable<QueueJob> Reserved(QueueContext context) =>
        context.QueueJobs.Where(job => job.ReservedAt != null);

    public static List<QueueJob> OlderReservations(QueueContext context, DateTime cutoffUtc) =>
        [
            .. context
                .QueueJobs.AsNoTracking()
                .Where(job => job.ReservedAt != null && job.ReservedAt < cutoffUtc),
        ];

    public static List<QueueJob> Stranded(
        QueueContext context,
        byte maxAttempts,
        byte maxInterruptions
    ) =>
        [
            .. context
                .QueueJobs.AsNoTracking()
                .Where(job =>
                    job.ReservedAt == null
                    && (job.Attempts >= maxAttempts || job.Interruptions >= maxInterruptions)
                ),
        ];

    public static Task<List<QueueJob>> UnhashedAsync(
        QueueContext context,
        int limit,
        CancellationToken cancellationToken
    ) =>
        context
            .QueueJobs.Where(job => job.PayloadHash == string.Empty)
            .OrderBy(job => job.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);
}
