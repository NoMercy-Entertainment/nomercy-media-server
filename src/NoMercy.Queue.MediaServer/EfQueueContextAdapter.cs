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
using NoMercy.Database;
using NoMercy.Database.Models.Queue;
using NoMercy.Database.Queries.Jobs;
using NoMercyQueue.Core;
using NoMercyQueue.Core.Interfaces;
using NoMercyQueue.Core.Models;

namespace NoMercy.Queue.MediaServer;

public class EfQueueContextAdapter : IQueueContext
{
    public static readonly Func<
        QueueContext,
        byte,
        string,
        long?,
        DateTime,
        QueueJob?
    > ReserveJobQuery = QueueJobQueries.ReserveJobQuery;

    // Narrowed by hash, decided on the payload: the hash is what the index can serve,
    // and the payload comparison is what dedup has always meant, so a collision costs
    // one extra row read rather than a silently swallowed job.
    public static readonly Func<QueueContext, string, string, bool> ExistsQuery =
        QueueJobQueries.ExistsQuery;

    private static readonly System.Linq.Expressions.Expression<
        Func<CronJob, CronJobModel>
    > CronProjection = schedule => new CronJobModel
    {
        Id = schedule.Id,
        Name = schedule.Name,
        CronExpression = schedule.CronExpression,
        JobType = schedule.JobType,
        Parameters = schedule.Parameters,
        IsEnabled = schedule.IsEnabled,
        LastRun = schedule.LastRun,
        NextRun = schedule.NextRun,
    };

    private static readonly Func<CronJob, CronJobModel> MapSchedule = CronProjection.Compile();

    private readonly Func<QueueContext> _contextFactory;
    private readonly bool _ownsContext;

    /// <summary>
    /// Creates an adapter that manages its own QueueContext per operation (thread-safe).
    /// </summary>
    public EfQueueContextAdapter()
    {
        _contextFactory = static () => new();
        _ownsContext = true;
        DropLegacyEncoderTaskRows();
    }

    /// <summary>
    /// One-time post-collapse migration: video encoding used to split a
    /// coordinator (<c>encoder</c>) from a separate child job type dispatched
    /// onto the <c>encoder-task</c> queue. That child job type no longer
    /// exists in this build — every bundle now runs inline on the
    /// coordinator's own row — so any row still sitting on <c>encoder-task</c>
    /// belongs to a class this process can no longer deserialize.
    /// <para>
    /// Runs here, in the constructor, rather than as a hosted service: this
    /// adapter is resolved (and this constructor runs) while
    /// <c>QueueRunner</c> is being built, strictly before
    /// <c>QueueRunner.Initialize()</c> spawns a single worker thread. A
    /// worker that reserved one of these rows would fail to deserialize it,
    /// and <c>JobQueue.FailJob</c> would walk that failure up the
    /// <c>ParentJobId</c> chain and dead-letter the still-healthy coordinator
    /// that dispatched it — exactly the in-flight-encode data loss this
    /// upgrade must not cause. Deleting the row instead is safe: whatever it
    /// already finished is durably recorded in <c>EncodeTaskOutcome</c>
    /// (a separate table in <c>media.db</c>, untouched by this), and the
    /// coordinator's own <c>Bundles</c>/<c>CurrentBundleIndex</c> state
    /// already has everything it needs to redo that one bundle inline on its
    /// next wake-up if it wasn't finished yet.
    /// </para>
    /// </summary>
    private void DropLegacyEncoderTaskRows()
    {
        try
        {
            using QueueContext context = _contextFactory();
            int removed = QueueJobQueries.DropLegacyEncoderTasks(context);

            if (removed > 0)
            {
                Console.WriteLine(
                    $"[EfQueueContextAdapter] Dropped {removed} legacy 'encoder-task' row(s) left over from the pre-collapse two-job-type encoder architecture."
                );
            }
        }
        catch
        {
            // Best-effort: a fresh/pre-migration database has no QueueJobs
            // table yet (schema migrations run later in boot). Nothing to
            // drop in that case, and nothing here may block construction.
        }
    }

    /// <summary>
    /// Creates an adapter using a shared QueueContext (for tests with in-memory databases).
    /// The caller is responsible for disposing the context.
    /// </summary>
    public EfQueueContextAdapter(QueueContext context)
    {
        _contextFactory = () => context;
        _ownsContext = false;
    }

    private QueueContext AcquireContext() => _contextFactory();

    private void ReleaseContext(QueueContext context)
    {
        if (_ownsContext)
            context.Dispose();
    }

    private T Execute<T>(Func<QueueContext, T> operation)
    {
        QueueContext context = AcquireContext();
        try
        {
            return operation(context);
        }
        finally
        {
            ReleaseContext(context);
        }
    }

    private void Execute(Action<QueueContext> operation)
    {
        QueueContext context = AcquireContext();
        try
        {
            operation(context);
        }
        finally
        {
            ReleaseContext(context);
        }
    }

    public void AddJob(QueueJobModel job)
    {
        Execute(context =>
        {
            QueueJob entity = new()
            {
                Priority = job.Priority,
                Queue = job.Queue,
                Payload = job.Payload,
                PayloadHash = QueuePayloadHash.For(job.Payload),
                OriginalPayloadHash = QueuePayloadHash.Original(
                    job.OriginalPayloadHash,
                    job.Payload
                ),
                SharedInputKey = job.SharedInputKey,
                Attempts = job.Attempts,
                Interruptions = job.Interruptions,
                ReservedAt = job.ReservedAt,
                AvailableAt = job.AvailableAt,
                CreatedAt = job.CreatedAt,
                ParentJobId = job.ParentJobId,
                GroupTag = job.GroupTag,
            };
            QueueJobQueries.Add(context, entity);
            context.SaveChanges();
            context.ChangeTracker.Clear();
            job.Id = entity.Id;
        });
    }

    public void RemoveJob(QueueJobModel job)
    {
        Execute(context =>
        {
            QueueJobQueries.RemoveOrAttach(context, job);
            context.SaveChanges();
            context.ChangeTracker.Clear();
        });
    }

    public QueueJobModel? GetNextJob(
        string queueName,
        byte maxAttempts,
        long? currentJobId,
        DateTime now
    )
    {
        return Execute<QueueJobModel?>(context =>
        {
            if (string.IsNullOrEmpty(queueName))
            {
                QueueJob? anyJob = QueueJobQueries.First(context);
                return anyJob switch
                {
                    null => null,
                    _ => ToModel(anyJob),
                };
            }

            QueueJob? job = ReserveJobQuery(context, maxAttempts, queueName, currentJobId, now);
            return job switch
            {
                null => null,
                _ => ToModel(job),
            };
        });
    }

    public QueueJobModel? FindJob(int id)
    {
        return Execute<QueueJobModel?>(context =>
        {
            QueueJob? job = QueueJobQueries.Find(context, id);
            return job switch
            {
                null => null,
                _ => ToModel(job),
            };
        });
    }

    public bool JobExists(string payload)
    {
        string payloadHash = QueuePayloadHash.For(payload);
        return Execute(context => ExistsQuery(context, payloadHash, payload));
    }

    public QueueJobModel? FindJobByPayloadHash(string payloadHash)
    {
        return Execute<QueueJobModel?>(context =>
        {
            // PayloadHash is the fallback for a row the migration did not backfill.
            QueueJob? job = QueueJobQueries.ByHash(context, payloadHash);

            return job switch
            {
                null => null,
                _ => ToModel(job),
            };
        });
    }

    public FailedJobModel? FindFailedJobByPayloadHash(string payloadHash)
    {
        return Execute<FailedJobModel?>(context =>
        {
            // Failed rows from before the column existed have it empty and are
            // matched on their payload. The failed table is small.
            FailedJob? failed = FailedJobQueries.ByHash(context, payloadHash);

            return failed switch
            {
                null => null,
                _ => ToFailedModel(failed),
            };
        });
    }

    public void UpdateJob(QueueJobModel job) => UpdateQueued(job.Id, row =>
        {
            row.Priority = job.Priority;
            row.Queue = job.Queue;
            row.Attempts = job.Attempts;
            row.Interruptions = job.Interruptions;
            row.ReservedAt = job.ReservedAt;
            row.AvailableAt = job.AvailableAt;
        });

    public void UpdateJobPayload(int jobId, string newPayload, DateTime availableAt) =>
        UpdateQueued(jobId, row =>
        {
            row.Payload = newPayload;
            row.PayloadHash = QueuePayloadHash.For(newPayload);
            row.ReservedAt = null;
            row.AvailableAt = availableAt;
            row.Attempts = 0;
        });

    public void ClearInterruptions(int jobId) => UpdateQueued(jobId, row => row.Interruptions = 0);

    private void UpdateQueued(int jobId, Action<QueueJob> update) =>
        Execute(context =>
        {
            QueueJob? row = QueueJobQueries.Find(context, jobId);
            if (row is null)
                return;
            update(row);
            SaveAndClear(context);
        });

    private static void SaveAndClear(QueueContext context)
    {
        context.SaveChanges();
        context.ChangeTracker.Clear();
    }

    private static void ReleaseReservation(QueueJob row)
    {
        row.ReservedAt = null;
        row.Attempts = (byte)Math.Max(0, row.Attempts - 1);
        row.Interruptions = (byte)Math.Min(byte.MaxValue, row.Interruptions + 1);
    }

    public void ResetAllReservedJobs()
    {
        Execute(context =>
        {
            foreach (QueueJob job in QueueJobQueries.Reserved(context))
                ReleaseReservation(job);
            SaveAndClear(context);
        });
    }

    public IReadOnlyList<QueueJobModel> GetReservedJobsOlderThan(DateTime cutoffUtc)
    {
        return Execute(context =>
        {
            List<QueueJob> rows = QueueJobQueries.OlderReservations(context, cutoffUtc);
            return rows.Select(ToModel).ToList();
        });
    }

    public IReadOnlyList<QueueJobModel> GetStrandedJobs(byte maxAttempts, byte maxInterruptions)
    {
        return Execute(context =>
        {
            List<QueueJob> rows = QueueJobQueries.Stranded(context, maxAttempts, maxInterruptions);
            return rows.Select(ToModel).ToList();
        });
    }

    private static FailedJob FailureRow(FailedJobModel model) =>
        new()
        {
            Uuid = model.Uuid,
            Connection = model.Connection,
            Queue = model.Queue,
            Payload = model.Payload,
            Exception = model.Exception,
            FailedAt = model.FailedAt,
            ParentJobId = model.ParentJobId,
        };

    public void AddFailedJob(FailedJobModel failedJob)
    {
        Execute(context =>
        {
            FailedJob entity = FailureRow(failedJob);
            entity.OriginalPayloadHash = failedJob.OriginalPayloadHash;
            FailedJobQueries.Add(context, entity);
            SaveAndClear(context);
        });
    }

    public void RemoveFailedJob(FailedJobModel failedJob)
    {
        Execute(context =>
        {
            FailedJob? entity = FailedJobQueries.Find(context, failedJob.Id);
            if (entity != null)
            {
                FailedJobQueries.Remove(context, entity);
                context.SaveChanges();
                context.ChangeTracker.Clear();
            }
        });
    }

    public void AddFailedJobAndRemoveJob(FailedJobModel failedJob, QueueJobModel job)
    {
        Execute(context =>
        {
            FailedJob failedEntity = FailureRow(failedJob);
            string hash = string.IsNullOrEmpty(failedJob.OriginalPayloadHash) switch
            {
                true => job.OriginalPayloadHash,
                false => failedJob.OriginalPayloadHash,
            };
            failedEntity.OriginalPayloadHash = QueuePayloadHash.Original(hash, failedJob.Payload);
            FailedJobQueries.Add(context, failedEntity);
            QueueJobQueries.RemoveOrAttach(context, job);
            SaveAndClear(context);
            failedJob.Id = failedEntity.Id;
        });
    }

    public FailedJobModel? FindFailedJob(int id)
    {
        return Execute<FailedJobModel?>(context =>
        {
            FailedJob? entity = FailedJobQueries.Find(context, id);
            return entity switch
            {
                null => null,
                _ => ToFailedModel(entity),
            };
        });
    }

    private static readonly System.Linq.Expressions.Expression<
        Func<FailedJob, FailedJobModel>
    > FailureProjection = failure => new FailedJobModel
    {
        Id = failure.Id,
        Uuid = failure.Uuid,
        Connection = failure.Connection,
        Queue = failure.Queue,
        Payload = failure.Payload,
        Exception = failure.Exception,
        FailedAt = failure.FailedAt,
        ParentJobId = failure.ParentJobId,
    };

    private static readonly Func<FailedJob, FailedJobModel> MapFailure =
        FailureProjection.Compile();

    public IReadOnlyList<FailedJobModel> GetFailedJobs(long? failedJobId = null) =>
        Execute(context =>
            FailedJobQueries.Matching(context, failedJobId).Select(FailureProjection).ToList()
        );

    public IReadOnlyList<CronJobModel> GetEnabledCronJobs() =>
        Execute(context => CronJobQueries.Enabled(context).Select(CronProjection).ToList());

    public CronJobModel? FindCronJobByName(string name)
    {
        return Execute<CronJobModel?>(context =>
        {
            CronJob? entity = CronJobQueries.ByName(context, name);
            return entity switch
            {
                null => null,
                _ => ToCronModel(entity),
            };
        });
    }

    public void AddCronJob(CronJobModel cronJob)
    {
        Execute(context =>
        {
            CronJob entity = new()
            {
                Name = cronJob.Name,
                CronExpression = cronJob.CronExpression,
                JobType = cronJob.JobType,
                Parameters = cronJob.Parameters,
                IsEnabled = cronJob.IsEnabled,
                LastRun = cronJob.LastRun,
                NextRun = cronJob.NextRun,
            };
            CronJobQueries.Add(context, entity);
            context.SaveChanges();
            context.ChangeTracker.Clear();
        });
    }

    public void UpdateCronJob(CronJobModel cronJob)
    {
        Execute(context =>
        {
            CronJob? row = CronJobQueries.Find(context, cronJob.Id);
            if (row is null)
                return;

            row.CronExpression = cronJob.CronExpression;
            row.IsEnabled = cronJob.IsEnabled;
            row.LastRun = cronJob.LastRun;
            row.NextRun = cronJob.NextRun;
            SaveAndClear(context);
        });
    }

    public void RemoveCronJob(CronJobModel cronJob)
    {
        Execute(context =>
        {
            CronJob? entity = CronJobQueries.Find(context, cronJob.Id);
            if (entity != null)
            {
                CronJobQueries.Remove(context, entity);
                context.SaveChanges();
                context.ChangeTracker.Clear();
            }
        });
    }

    // No-op: this adapter persists eagerly inside each Execute(...) unit of work
    // (every mutating method opens a scoped DbContext and calls SaveChanges before
    // returning), so there is no deferred change set to flush here. The method is
    // retained to satisfy IQueueContext, whose callers invoke SaveChanges() after
    // mutations assuming deferred persistence.
    public void SaveChanges() { }

    public void Dispose() { }

    public bool IsParentFailed(int parentJobId)
    {
        return Execute(context =>
        {
            return FailedJobQueries.IsParentFailed(context, parentJobId);
        });
    }

    private static QueueJobModel ToModel(QueueJob entity)
    {
        return new()
        {
            Id = entity.Id,
            Priority = entity.Priority,
            Queue = entity.Queue,
            Payload = entity.Payload,
            OriginalPayloadHash = entity.OriginalPayloadHash,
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
        FailedJobModel model = MapFailure(entity);
        model.OriginalPayloadHash = entity.OriginalPayloadHash;
        return model;
    }

    private static CronJobModel ToCronModel(CronJob entity) => MapSchedule(entity);
}
