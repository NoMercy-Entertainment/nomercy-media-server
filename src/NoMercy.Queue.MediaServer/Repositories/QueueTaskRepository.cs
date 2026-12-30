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

using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Queue;
using NoMercy.Database.Queries.Jobs;
using NoMercyQueue.Core;
using NoMercyQueue.Core.Models;

namespace NoMercy.Queue.MediaServer.Repositories;

/// <inheritdoc cref="IQueueTaskRepository"/>
public class QueueTaskRepository(IDbContextFactory<QueueContext> queueContextFactory)
    : IQueueTaskRepository
{
    public async Task<List<QueueJobModel>> GetRecentJobsAsync(
        int limit,
        CancellationToken cancellationToken = default
    )
    {
        await using QueueContext context = await queueContextFactory.CreateDbContextAsync(
            cancellationToken
        );

        List<QueueJob> jobs = await QueueTaskQueries.RecentAsync(context, limit, cancellationToken);

        return [.. jobs.Select(ToModel)];
    }

    public async Task<List<int>> GetEncoderPrioritiesAsync(
        CancellationToken cancellationToken = default
    )
    {
        await using QueueContext context = await queueContextFactory.CreateDbContextAsync(
            cancellationToken
        );

        return await QueueTaskQueries.EncoderPrioritiesAsync(context, cancellationToken);
    }

    public async Task<List<QueueJobModel>> GetEncoderJobsByPriorityAsync(
        int priority,
        int limit,
        CancellationToken cancellationToken = default
    )
    {
        await using QueueContext context = await queueContextFactory.CreateDbContextAsync(
            cancellationToken
        );

        List<QueueJob> jobs = await QueueTaskQueries.EncoderPageAsync(
            context,
            priority,
            limit,
            cancellationToken
        );

        return [.. jobs.Select(ToModel)];
    }

    public async Task<List<QueueJobModel>> GetRunningEncoderJobsAsync(
        int limit,
        CancellationToken cancellationToken = default
    )
    {
        await using QueueContext context = await queueContextFactory.CreateDbContextAsync(
            cancellationToken
        );

        List<QueueJob> jobs = await QueueTaskQueries.RunningEncodersAsync(
            context,
            limit,
            cancellationToken
        );

        return [.. jobs.Select(ToModel)];
    }

    public async Task<Dictionary<Guid, int>> CountQueuedTracksByReleaseAsync(
        CancellationToken cancellationToken = default
    )
    {
        await using QueueContext context = await queueContextFactory.CreateDbContextAsync(
            cancellationToken
        );

        List<ReleaseTrackCountRow> counts =
            await EncoderCountQueries.QueuedTracksAsync<ReleaseTrackCountRow>(
                context,
                cancellationToken
            );

        Dictionary<Guid, int> byRelease = [];
        foreach (ReleaseTrackCountRow count in counts)
            if (Guid.TryParse(count.ReleaseId, out Guid releaseId))
                byRelease[releaseId] = count.Remaining;

        return byRelease;
    }

    public async Task<bool> QueueExistsAsync(
        string queueName,
        CancellationToken cancellationToken = default
    )
    {
        await using QueueContext context = await queueContextFactory.CreateDbContextAsync(
            cancellationToken
        );

        return await QueueTaskQueries.HasQueueAsync(context, queueName, cancellationToken);
    }

    public async Task<List<QueueJobModel>> GetJobsForQueueAsync(
        string queueName,
        CancellationToken cancellationToken = default
    )
    {
        await using QueueContext context = await queueContextFactory.CreateDbContextAsync(
            cancellationToken
        );

        List<QueueJob> jobs = await QueueTaskQueries.ByQueueAsync(
            context,
            queueName,
            cancellationToken
        );

        return [.. jobs.Select(ToModel)];
    }

    public async Task SetPrioritiesAsync(
        IReadOnlyDictionary<int, int> priorityByJobId,
        CancellationToken cancellationToken = default
    )
    {
        if (priorityByJobId.Count == 0)
            return;

        await using QueueContext context = await queueContextFactory.CreateDbContextAsync(
            cancellationToken
        );

        List<int> ids = [.. priorityByJobId.Keys];
        List<QueueJob> jobs = await QueueTaskQueries.TrackedAsync(context, ids, cancellationToken);

        foreach (QueueJob job in jobs)
            job.Priority = priorityByJobId[job.Id];

        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<List<FailedJobModel>> GetFailedJobsAsync(
        CancellationToken cancellationToken = default
    )
    {
        await using QueueContext context = await queueContextFactory.CreateDbContextAsync(
            cancellationToken
        );

        List<FailedJob> failedJobs = await QueueTaskQueries.FailuresAsync(
            context,
            cancellationToken
        );

        return [.. failedJobs.Select(ToFailedModel)];
    }

    public async Task<FailedJobModel?> FindFailedJobAsync(
        long id,
        CancellationToken cancellationToken = default
    )
    {
        await using QueueContext context = await queueContextFactory.CreateDbContextAsync(
            cancellationToken
        );

        FailedJob? failedJob = await QueueTaskQueries.FailureAsync(context, id, cancellationToken);

        return failedJob switch
        {
            null => null,
            _ => ToFailedModel(failedJob),
        };
    }

    public async Task<QueueJobModel?> DeleteJobAsync(
        int id,
        CancellationToken cancellationToken = default
    )
    {
        await using QueueContext context = await queueContextFactory.CreateDbContextAsync(
            cancellationToken
        );

        QueueJob? job = await QueueTaskQueries.ByIdAsync(context, id, cancellationToken);
        if (job is null)
            return null;

        QueueJobModel model = ToModel(job);

        QueueJobQueries.Remove(context, job);
        await context.SaveChangesAsync(cancellationToken);

        return model;
    }

    public async Task<bool> UpdateJobPriorityAsync(
        int id,
        int priority,
        CancellationToken cancellationToken = default
    )
    {
        await using QueueContext context = await queueContextFactory.CreateDbContextAsync(
            cancellationToken
        );

        QueueJob? job = await QueueTaskQueries.ByIdAsync(context, id, cancellationToken);
        if (job is null)
            return false;

        job.Priority = priority;
        await context.SaveChangesAsync(cancellationToken);

        return true;
    }

    public async Task<EncoderQueueCounts> GetEncoderQueueCountsAsync(
        CancellationToken cancellationToken = default
    )
    {
        await using QueueContext context = await queueContextFactory.CreateDbContextAsync(
            cancellationToken
        );

        List<QueueKindCountRow> counts =
            await EncoderCountQueries.QueueCountsAsync<QueueKindCountRow>(
                context,
                cancellationToken
            );

        int videoPending = counts.FirstOrDefault(row => row.Kind == "video")?.Pending ?? 0;
        int maintenancePending = counts.FirstOrDefault(row => row.Kind == "maintenance")?.Pending
            ?? 0;
        int runningTotal = counts.Sum(row => row.Running);

        return new(videoPending, maintenancePending, runningTotal);
    }

    public async Task<int> GetEncoderQueueDepthAsync(CancellationToken cancellationToken = default)
    {
        await using QueueContext context = await queueContextFactory.CreateDbContextAsync(
            cancellationToken
        );

        return await QueueTaskQueries.EncoderDepthAsync(context, cancellationToken);
    }

    public async Task<List<QueueJobModel>> GetEncoderQueueJobsAsync(
        CancellationToken cancellationToken = default
    )
    {
        await using QueueContext context = await queueContextFactory.CreateDbContextAsync(
            cancellationToken
        );

        List<QueueJob> jobs = await QueueTaskQueries.EncoderQueueAsync(context, cancellationToken);

        return [.. jobs.Select(ToModel)];
    }

    public async Task<int> GetQueueJobCountAsync(CancellationToken cancellationToken = default)
    {
        await using QueueContext context = await queueContextFactory.CreateDbContextAsync(
            cancellationToken
        );

        return await QueueTaskQueries.CountAsync(context, cancellationToken);
    }

    public async Task<int> GetFailedJobCountAsync(CancellationToken cancellationToken = default)
    {
        await using QueueContext context = await queueContextFactory.CreateDbContextAsync(
            cancellationToken
        );

        return await QueueTaskQueries.FailureCountAsync(context, cancellationToken);
    }

    private static QueueJobModel ToModel(QueueJob entity)
    {
        return new()
        {
            Id = entity.Id,
            Priority = entity.Priority,
            Queue = entity.Queue,
            Payload = entity.Payload,
            SharedInputKey = entity.SharedInputKey,
            Attempts = entity.Attempts,
            Interruptions = entity.Interruptions,
            ReservedAt = entity.ReservedAt,
            AvailableAt = entity.AvailableAt,
            CreatedAt = entity.CreatedAt,
            ParentJobId = entity.ParentJobId,
            GroupTag = entity.GroupTag,
        };
    }

    private static FailedJobModel ToFailedModel(FailedJob entity)
    {
        return new()
        {
            Id = entity.Id,
            Uuid = entity.Uuid,
            Connection = entity.Connection,
            Queue = entity.Queue,
            Payload = entity.Payload,
            Exception = entity.Exception,
            FailedAt = entity.FailedAt,
            ParentJobId = entity.ParentJobId,
        };
    }

    /// <summary>Tracks of one release still on the encoder queue, counted in SQL.</summary>
    private sealed class ReleaseTrackCountRow
    {
        public string? ReleaseId { get; set; }
        public int Remaining { get; set; }
    }

    /// <summary>
    /// How much encoder work of one kind is waiting and how much is in flight.
    /// </summary>
    private sealed class QueueKindCountRow
    {
        public string? Kind { get; set; }
        public int Pending { get; set; }
        public int Running { get; set; }
    }
}
