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

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NoMercy.NmSystem.Lifecycle;
using NoMercyQueue.Core;
using NoMercyQueue.Core.Interfaces;
using NoMercyQueue.Core.Models;
using NoMercyQueue.Core.Progress;
using NoMercyQueue.Core.Resources;
using BootStage = NoMercy.NmSystem.Lifecycle.BootStage;
using Exception = System.Exception;

namespace NoMercyQueue.Workers;

public class QueueWorker(
    JobQueue queue,
    string name = "default",
    QueueRunner? runner = null,
    ILogger<QueueWorker>? logger = null,
    IServiceScopeFactory? scopeFactory = null,
    IServerReadinessGate? readinessGate = null,
    IServerPhaseTracker? phaseTracker = null,
    IResourceBudget? resourceBudget = null,
    IReadOnlySet<string>? resourceAwareQueues = null,
    IWorkerActivityGate? activityGate = null,
    BootStage readyStage = BootStage.All,
    CancellationToken hostStopping = default,
    JobRunLimits? runLimits = null,
    IJobProgressPublisher? progress = null,
    IBackgroundPause? backgroundPause = null
)
{
    private static readonly TimeSpan BudgetRetryDelay = TimeSpan.FromSeconds(5);

    private const int MaxTransientRetries = 5;
    private const int TransientRetryBaseMs = 3000;
    private const int TransientRetryJitterMs = 2000;

    private readonly IBackgroundPause _backgroundPause = backgroundPause ?? new BackgroundPause();

    private long? _currentJobId;
    private bool _isRunning = true;
    private CancellationTokenSource _stopCts = new();
    private readonly Lock _loopLock = new();

    // The currently-running poll loop task. Restart() must let the previous loop
    // fully exit before the next one starts polling, or the two overlap and share
    // _currentJobId — reserving/running the same job twice.
    private Task? _runTask;

    // Test seam: one live loop means one task, however often Start() is called.
    internal Task? RunTask => _runTask;

    /// <summary>
    /// Set when the resource budget gate rejected the most recent acquire
    /// attempt and cleared on the next successful acquire. Used to log the
    /// "budget saturated, retrying" line ONCE per saturation episode instead
    /// of every <see cref="BudgetRetryDelay"/> tick — multiple workers
    /// polling against a fully-leased semaphore otherwise spam the log with
    /// retry notices for the entire duration of the holding ffmpeg.
    /// </summary>
    private bool _suppressBudgetSaturationLog;
    private int _saturationRetryCount;
    private const int SaturationLogInterval = 120; // Log every 10 minutes (120 * 5s)

    private int CurrentIndex => runner?.GetWorkerIndex(name, this) ?? -1;

    // A normal host stop never calls Stop(); the worker learns of it only here.
    // The job's own cancel comes from this same token, whose state flips before
    // any callback runs, so a job that rethrows it always finds it set.
    private bool IsShuttingDown(CancellationToken stopToken) =>
        stopToken.IsCancellationRequested || hostStopping.IsCancellationRequested;

    /// <summary>
    /// True while this worker holds a reserved job (between
    /// <c>queue.ReserveJob</c> and <c>queue.DeleteJob</c>, or the moment the
    /// job is detached). False when the worker thread is alive but waiting for
    /// the next job — a spawned worker is not the same as a busy worker.
    ///
    /// <para>Consumed by the encoder's hardware-benchmark deferral
    /// (see <c>EncoderActivityProbe</c>) so calibration runs only when
    /// the queue is genuinely idle, not just whenever a worker thread
    /// happens to exist.</para>
    /// </summary>
    public bool IsProcessingJob => _currentJobId is not null;

    public event WorkCompletedEventHandler WorkCompleted = delegate { };

    public async Task StartAsync(CancellationToken stopToken)
    {
        if (phaseTracker is not null)
        {
            // Per-worker poll-loop lines were ~one per worker thread; the single
            // "Queue workers spawned per queue" summary in QueueRunner covers this.
            await phaseTracker.WhenReachedAsync(readyStage, stopToken).ConfigureAwait(false);
        }
        else if (readinessGate is not null)
        {
            await readinessGate.WaitForReadyAsync(stopToken).ConfigureAwait(false);
        }

        if (IsShuttingDown(stopToken))
            return;

        while (_isRunning && !IsShuttingDown(stopToken))
        {
            if (_backgroundPause.IsPaused)
            {
                if (await WaitForResumeOrStopAsync(stopToken))
                    break;

                continue;
            }

            // Playback-activity gate: while a user is actively streaming, defer
            // reserving new jobs for NAS-read-heavy queues (library/file/import/
            // extras) so segment serves don't compete with background scans for
            // the same NFS mount. Nothing is reserved or released here — this
            // runs BEFORE ReserveJob, so it never disturbs the resource-budget
            // gate or dequeue ordering below.
            if (activityGate is not null && activityGate.ShouldDefer(name))
            {
                if (await WaitOrStopAsync(activityGate.DeferInterval, stopToken))
                    break;

                continue;
            }

            QueueJobModel? job = queue.ReserveJob(name, _currentJobId);

            if (job != null)
            {
                // Resource-budget gate: for resource-aware queues, check
                // whether the budget has a free slot before executing. If
                // not, release the reservation and let the job be picked up
                // again after a short delay.
                //
                // Dispatch order itself needs no gate here: encoder-task's
                // own ReserveJobQuery (Priority DESC, Id ASC) already governs
                // which child runs next among what has been decomposed, and
                // the "encoder" queue's own reserve governs which coordinator
                // decomposes next. A cross-queue peek that also deferred to
                // an eligible-but-undecomposed coordinator livelocked every
                // encoder-task worker whenever the single coordinator thread
                // was busy elsewhere — coordinators and children never
                // compete for the same execution slot, so there is nothing
                // for a peek across them to correctly arbitrate.
                ResourceLease? lease = null;

                if (resourceBudget is not null && resourceAwareQueues?.Contains(name) == true)
                {
                    BudgetAcquireOutcome outcome = TryAcquireBudget(job, out lease);

                    if (
                        outcome == BudgetAcquireOutcome.GpuDeviceAbsent
                        && TryDegradeToSoftware(job)
                    )
                    {
                        // Job was re-planned onto its now-CPU queue with a
                        // software ResourceRequirement and requeued under its
                        // original row — this reservation must be dropped
                        // here (not released back to this queue) so it isn't
                        // picked up again; Requeue already signalled
                        // WorkAvailable for the destination queue's workers.
                        continue;
                    }

                    if (outcome != BudgetAcquireOutcome.Granted)
                    {
                        queue.ReleaseReservation(job, BudgetRetryDelay);

                        // Honor the full retry interval — using WorkAvailable
                        // here would let an unrelated Enqueue wake us up early
                        // and immediately re-probe the budget, which spins
                        // through deferred jobs at DB-query rate when many
                        // are stacked up under headroom denial. The wait stays
                        // cancellation-aware without holding a pool thread (#723).
                        if (await WaitOrStopAsync(BudgetRetryDelay, stopToken))
                            break;

                        continue;
                    }
                }

                _currentJobId = job.Id;

                JobRunOutcome? runOutcome = await RunJobAsync(new(job, lease), stopToken);
                _currentJobId = null;

                if (runOutcome == JobRunOutcome.Succeeded)
                    OnWorkCompleted(EventArgs.Empty);

                if (runOutcome == JobRunOutcome.Interrupted)
                    break;
            }
            else
            {
                OnWorkCompleted(EventArgs.Empty);

                try
                {
                    // A synchronous wait here held one pool thread per idle worker
                    // and starved the server's request handling (#723).
                    await queue.WorkAvailable.WaitAsync(TimeSpan.FromSeconds(5), stopToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    /// <summary>
    /// Outcome of a budget-gate probe. <see cref="Saturated"/> means the
    /// requirement is fine but no slot is free right now — worth retrying.
    /// <see cref="GpuDeviceAbsent"/> means the requirement pins a GPU device
    /// key that is not (and will never be) registered on this host — no
    /// amount of retrying opens that gate, so the caller must degrade the
    /// job instead.
    /// </summary>
    private enum BudgetAcquireOutcome
    {
        Granted,
        Saturated,
        GpuDeviceAbsent,
    }

    /// <summary>
    /// Attempts to acquire budget for the given job payload. Sets
    /// <paramref name="lease"/> when a slot is available.
    /// </summary>
    private BudgetAcquireOutcome TryAcquireBudget(QueueJobModel job, out ResourceLease? lease)
    {
        lease = null;

        if (resourceBudget is null)
            return BudgetAcquireOutcome.Granted;

        ResourceRequirement? requirement = ExtractRequirement(job);
        if (requirement is null)
            return BudgetAcquireOutcome.Granted;

        try
        {
            lease = resourceBudget.TryAcquire(requirement, TimeSpan.Zero);
        }
        catch (Exception ex)
        {
            // The resource budget might throw if a GPU device key is unknown or other logic errors.
            // We treat this as a temporary "saturated" state so the job stays
            // in the queue until hardware detection completes or the requirement
            // changes.
            if (!_suppressBudgetSaturationLog)
            {
                logger?.LogWarning(
                    "[{Queue}] budget acquisition failed for job {JobId}: {Message}. Will retry every {Delay}s.",
                    [name, job.Id, ex.Message, BudgetRetryDelay.TotalSeconds]
                );
                _suppressBudgetSaturationLog = true;
            }

            return BudgetAcquireOutcome.Saturated;
        }

        if (lease is null)
        {
            // Log the FIRST saturated retry per episode, and then every
            // SaturationLogInterval retries thereafter. A long-running
            // ffmpeg bundle can hold the semaphore for tens of minutes; with
            // four workers polling every BudgetRetryDelay against a fully-
            // leased budget, an Info-level log per retry produces thousands
            // of identical lines that drown out the rest of the encoder log
            // and (via synchronous Serilog sinks) contribute to host
            // unresponsiveness. The flag resets on the next successful
            // acquire so a new saturation episode logs once again.
            _saturationRetryCount++;
            bool shouldLog =
                !_suppressBudgetSaturationLog
                || (_saturationRetryCount % SaturationLogInterval == 0);

            if (shouldLog)
            {
                int gpuAvailable = requirement.GpuDeviceKey switch
                {
                    not null => resourceBudget.AvailableGpuEncoderSlots(requirement.GpuDeviceKey),
                    _ => -1,
                };
                int cpuAvailable = resourceBudget.AvailableCpuThreads();

                logger?.LogInformation(
                    "[{Queue}] budget saturated for job {JobId} ({Requirement}) — GPU slots available: {Gpu}, CPU threads available: {Cpu}. Still retrying every {Delay}s.",
                    [
                        name,
                        job.Id,
                        requirement,
                        gpuAvailable,
                        cpuAvailable,
                        BudgetRetryDelay.TotalSeconds,
                    ]
                );
                _suppressBudgetSaturationLog = true;
            }

            // A busy-but-present GPU is worth retrying. A GPU device key that
            // isn't registered at all never opens — the requirement itself
            // must degrade rather than loop here forever.
            if (
                requirement.GpuDeviceKey is not null
                && !resourceBudget.IsGpuDeviceRegistered(requirement.GpuDeviceKey)
            )
            {
                return BudgetAcquireOutcome.GpuDeviceAbsent;
            }

            return BudgetAcquireOutcome.Saturated;
        }

        _suppressBudgetSaturationLog = false;
        _saturationRetryCount = 0;
        return BudgetAcquireOutcome.Granted;
    }

    /// <summary>
    /// Re-plans a job whose GPU requirement is permanently unsatisfiable (see
    /// <see cref="BudgetAcquireOutcome.GpuDeviceAbsent"/>) onto a software/CPU
    /// requirement and reroutes it to that job's own (now CPU) queue. Returns
    /// false when the job doesn't implement <see cref="IResourceDegradable"/>
    /// or has no software fallback — the caller keeps the original reservation
    /// in place and retries rather than dropping work it cannot confidently
    /// degrade.
    /// </summary>
    private bool TryDegradeToSoftware(QueueJobModel job)
    {
        object deserialized;
        try
        {
            deserialized = SerializationHelper.Deserialize<object>(job.Payload);
        }
        catch (Exception ex)
        {
            logger?.LogWarning(
                ex,
                "[{Queue}] failed to deserialize job {JobId} while degrading an absent-GPU requirement",
                [name, job.Id]
            );
            return false;
        }

        if (deserialized is not IResourceDegradable degradable)
            return false;

        string? gpuDeviceKey = (deserialized as IHasResourceRequirement)
            ?.ResourceRequirement
            ?.GpuDeviceKey;

        IShouldQueue? degraded = degradable.DegradeToSoftware();
        if (degraded is null)
            return false;

        string newPayload = SerializationHelper.Serialize(degraded);

        logger?.LogWarning(
            "[{Queue}] job {JobId} requires GPU device '{GpuKey}' which is not present on this "
                + "host — degrading to software and rerouting to '{NewQueue}'.",
            [name, job.Id, gpuDeviceKey, degraded.QueueName]
        );

        queue.Requeue(job, degraded.QueueName, newPayload);
        return true;
    }

    /// <summary>
    /// Lightly deserializes the job payload to read just the
    /// <see cref="ResourceRequirement"/> from an <see cref="IHasResourceRequirement"/>
    /// job without executing the full deserialization path.
    /// Returns null when the job does not carry resource metadata.
    /// </summary>
    private static ResourceRequirement? ExtractRequirement(QueueJobModel job)
    {
        try
        {
            object deserialized = SerializationHelper.Deserialize<object>(job.Payload);
            if (deserialized is IHasResourceRequirement carrier)
                return carrier.ResourceRequirement;
        }
        catch
        {
            // Deserialization failure here is non-fatal — skip the gate.
        }

        return null;
    }

    protected virtual void OnWorkCompleted(EventArgs e)
    {
        WorkCompleted.Invoke(this, e);
    }

    /// <summary>
    /// Executes a job with transparent retry for transient SQLite errors (SQLITE_BUSY /
    /// "database is locked").  These retries do NOT consume the job's attempt count —
    /// they exist to absorb short-lived write-lock contention that is normal under
    /// concurrent queue workers sharing a single SQLite database.
    /// <para>
    /// When a <see cref="IServiceScopeFactory"/> is available and the job implements
    /// <see cref="IJobStorageInjector"/>, a fresh DI scope is opened per execution,
    /// storage services are resolved and set on the job, and the scope is disposed
    /// when the job completes (success or failure).
    /// </para>
    /// <para>Returns the instance that actually ran. Under DI that is the rebuilt
    /// job, not the one passed in, and post-run state the caller needs — see
    /// <see cref="ISelfRescheduling"/> — lives only on the instance that ran.</para>
    /// </summary>
    /// <summary>
    /// Whether this worker's service provider is gone, so no further job can be
    /// scoped and the one that just threw was not at fault.
    /// </summary>
    /// <remarks>
    /// Asked by creating a scope and throwing it away, because that is the exact
    /// operation the job path performs. With no factory at all there is nothing to
    /// dispose, so the exception came from the job itself.
    /// </remarks>
    private bool CannotRunAnotherJob()
    {
        if (scopeFactory is null)
            return false;

        try
        {
            using IServiceScope probe = scopeFactory.CreateScope();
            return false;
        }
        catch (ObjectDisposedException)
        {
            return true;
        }
    }

    /// <summary>True when the stop token fired before <paramref name="delay"/> passed.</summary>
    private static async Task<bool> WaitOrStopAsync(TimeSpan delay, CancellationToken stopToken)
    {
        try
        {
            await Task.Delay(delay, stopToken);
            return false;
        }
        catch (OperationCanceledException)
        {
            return true;
        }
    }

    /// <summary>True when this worker was stopped before the server pause ended.</summary>
    private async Task<bool> WaitForResumeOrStopAsync(CancellationToken stopToken)
    {
        using CancellationTokenSource stopping = CancellationTokenSource.CreateLinkedTokenSource(
            stopToken,
            hostStopping
        );
        try
        {
            await _backgroundPause.WaitWhilePausedAsync(stopping.Token);
            return false;
        }
        catch (OperationCanceledException)
        {
            return true;
        }
    }

    /// <summary>Runs a job and records its result. Null = detached: it keeps its row and lease and records its result later.</summary>
    private async Task<JobRunOutcome?> RunJobAsync(JobRun run, CancellationToken stopToken)
    {
        queue.RunStarted(run);

        if (runLimits is null)
            return await ExecuteAndRecordAsync(run, stopToken);

        // Task.Run: a job that blocks its thread before its first await never hands back a task.
        Task<JobRunOutcome> execution = Task.Run(() => ExecuteAndRecordAsync(run, stopToken));
        if (await EndsWithinAsync(execution, runLimits.DetachAfter))
            return await execution;

        Task<JobRunOutcome> result = FailPastTotalLimitAsync(run, execution);
        if (!await TryTakeDetachSlotAsync(run, result))
            return await result;

        logger?.LogWarning(
            "QueueWorker {Name} - {CurrentIndex}: Job {JobId} ({JobType}) ran longer than {Limit} — it runs on alone, the worker takes the next job",
            [name, CurrentIndex, run.Job.Id, run.JobType, runLimits.DetachAfter]
        );

        _ = FollowDetachedAsync(run, result, runLimits.DetachSlots);
        return null;
    }

    private async Task<JobRunOutcome> ExecuteAndRecordAsync(JobRun run, CancellationToken stopToken)
    {
        IShouldQueue? executed = null;
        Exception? failure = null;

        try
        {
            object payload = SerializationHelper.Deserialize<object>(run.Job.Payload);
            if (payload is not IShouldQueue job)
                throw new InvalidOperationException(
                    $"Job payload deserialized to {payload.GetType().FullName} which does not implement IShouldQueue"
                );

            run.JobType = job.GetType().Name;
            executed = await ExecuteWithTransientRetry(job, run.Job);
        }
        catch (Exception ex)
        {
            failure = ex;
        }

        if (!run.TrySettle())
        {
            logger?.LogInformation(
                failure,
                "QueueWorker {Name} - {CurrentIndex}: Job {JobId} ended after it was failed for running too long — its result is ignored",
                [name, CurrentIndex, run.Job.Id]
            );
            return JobRunOutcome.Failed;
        }

        try
        {
            return failure switch
            {
                null => RecordSuccess(run, executed),
                _ => RecordFailure(run, failure, stopToken),
            };
        }
        finally
        {
            EndRun(run);
        }
    }

    private JobRunOutcome RecordSuccess(JobRun run, IShouldQueue? executed)
    {
        QueueJobModel job = run.Job;

        // A coordinator that rewrote its own row is still queued —
        // deleting it here would drop the encode mid-flight.
        if (executed is not ISelfRescheduling { RescheduledInPlace: true })
        {
            queue.DeleteJob(job);
            PublishEnd(run, JobState.Completed, 100);
        }

        logger?.LogTrace(
            "QueueWorker {Name} - {CurrentIndex}: Job {JobId} of Type {ClassInstance} processed successfully",
            [name, CurrentIndex, job.Id, executed]
        );
        return JobRunOutcome.Succeeded;
    }

    private JobRunOutcome RecordFailure(JobRun run, Exception failure, CancellationToken stopToken)
    {
        QueueJobModel job = run.Job;

        // Shutdown interrupted the job (e.g. its ffmpeg child was torn down). Not a failure:
        // releasing also refunds the attempt, so restarts never dead-letter a healthy job.
        if (failure is OperationCanceledException && IsShuttingDown(stopToken))
        {
            queue.ReleaseReservation(job, TimeSpan.Zero);

            logger?.LogInformation(
                "QueueWorker {Name} - {CurrentIndex}: Job {JobId} interrupted by shutdown — released for retry",
                [name, CurrentIndex, job.Id]
            );
            return JobRunOutcome.Interrupted;
        }

        // The provider this worker scopes jobs against is gone, so the job is not at fault.
        // Both checks are needed: the HTTPS restart disposes the setup host without a stop signal.
        // With a live provider the job threw this itself and must spend an attempt.
        if (
            failure is ObjectDisposedException
            && (IsShuttingDown(stopToken) || CannotRunAnotherJob())
        )
        {
            queue.ReleaseReservation(job, TimeSpan.Zero);

            logger?.LogInformation(
                "QueueWorker {Name} - {CurrentIndex}: Job {JobId} scope disposed — released for retry",
                [name, CurrentIndex, job.Id]
            );
            return JobRunOutcome.Interrupted;
        }

        // The job said itself that it failed for good: no retry, and its reason goes out with the report.
        string? reason = null;
        if (failure is JobFailedException)
        {
            job.Attempts = queue.MaxAttempts;
            reason = failure.Message;
        }

        queue.FailJob(job, failure);

        // An attempt that will be retried is not the end of the job: its next run reports again.
        if (job.Attempts >= queue.MaxAttempts)
            PublishEnd(run, JobState.Failed, null, reason);

        logger?.LogError(
            "QueueWorker {Name} - {CurrentIndex}: Job {JobId} of Type {Payload} failed with error: {Error}",
            [name, CurrentIndex, job.Id, job.Payload, failure]
        );
        return JobRunOutcome.Failed;
    }

    private void PublishEnd(JobRun run, JobState state, double? percent, string? message = null) =>
        progress?.Publish(new((int)run.Job.Id, JobKind.Of(run.JobType), state, percent, message));

    /// <summary>The run's own result, or a failed job when the run is still going at its total limit.</summary>
    private async Task<JobRunOutcome> FailPastTotalLimitAsync(
        JobRun run,
        Task<JobRunOutcome> execution
    )
    {
        if (runLimits?.FailAfter is not { } failAfter)
            return await execution;

        TimeSpan remaining = failAfter - runLimits.DetachAfter;
        if (
            await EndsWithinAsync(
                execution,
                (remaining > TimeSpan.Zero) switch
                {
                    true => remaining,
                    false => TimeSpan.Zero,
                }
            ) || !run.TrySettle()
        )
            return await execution;

        try
        {
            // The row now belongs to the next boot or to the host that replaced this one.
            if (hostStopping.IsCancellationRequested || CannotRunAnotherJob())
                return JobRunOutcome.Interrupted;

            string message =
                $"Job {run.Job.Id} ({run.JobType}) was still running after {failAfter}";
            logger?.LogError(
                "QueueWorker {Name} - {CurrentIndex}: {Message} — failed as hung",
                [name, CurrentIndex, message]
            );

            // No retry: the hung run is still alive, so a retry would be a second copy.
            run.Job.Attempts = queue.MaxAttempts;
            queue.FailJob(run.Job, new TimeoutException(message));
            PublishEnd(run, JobState.Failed, null);
            return JobRunOutcome.Failed;
        }
        finally
        {
            EndRun(run);
        }
    }

    /// <summary>Waits for a free detach slot. False when the run ended first.</summary>
    private async Task<bool> TryTakeDetachSlotAsync(JobRun run, Task<JobRunOutcome> result)
    {
        SemaphoreSlim slots = runLimits!.DetachSlots;
        if (slots.Wait(TimeSpan.Zero))
            return true;

        logger?.LogWarning(
            "QueueWorker {Name} - {CurrentIndex}: Job {JobId} ({JobType}) ran longer than {Limit}, but too many jobs already run on alone — the worker stays with it",
            [name, CurrentIndex, run.Job.Id, run.JobType, runLimits.DetachAfter]
        );

        using CancellationTokenSource runEnded = new();
        Task slot = slots.WaitAsync(runEnded.Token);
        if (await Task.WhenAny(slot, result) == result)
            await runEnded.CancelAsync();

        try
        {
            await slot;
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    private async Task FollowDetachedAsync(
        JobRun run,
        Task<JobRunOutcome> result,
        SemaphoreSlim slots
    )
    {
        try
        {
            JobRunOutcome outcome = await result;
            logger?.LogInformation(
                "QueueWorker {Name}: detached job {JobId} ended: {Outcome}",
                [name, run.Job.Id, outcome]
            );

            if (outcome == JobRunOutcome.Succeeded)
                OnWorkCompleted(EventArgs.Empty);
        }
        catch (Exception ex)
        {
            logger?.LogError(
                ex,
                "QueueWorker {Name}: could not record the result of detached job {JobId}",
                [name, run.Job.Id]
            );
        }
        finally
        {
            slots.Release();
        }
    }

    private void EndRun(JobRun run)
    {
        queue.RunEnded(run);
        if (run.Lease is not null)
            resourceBudget?.Release(run.Lease);
    }

    private async Task<bool> EndsWithinAsync(Task task, TimeSpan limit)
    {
        using CancellationTokenSource taskEnded = new();
        Task first = await Task.WhenAny(task, _backgroundPause.DelayAsync(limit, taskEnded.Token));
        await taskEnded.CancelAsync();
        return first == task;
    }

    private async Task<IShouldQueue> ExecuteWithTransientRetry(
        IShouldQueue job,
        QueueJobModel queueJob
    )
    {
        IServiceScope? scope = null;

        if (scopeFactory is not null)
        {
            scope = scopeFactory.CreateScope();
            IServiceProvider serviceProvider = scope.ServiceProvider;

            // Rebuild the job through DI so constructor dependencies are injected,
            // then re-apply the serialized job data. Upstream deserialization yields
            // a data-only instance; services are resolved from the per-job scope.
            IShouldQueue rebuilt = (IShouldQueue)
                ActivatorUtilities.CreateInstance(serviceProvider, job.GetType());
            SerializationHelper.Populate(queueJob.Payload, rebuilt);
            job = rebuilt;

            // Back-compat: jobs not yet migrated to constructor injection still
            // receive their services via this post-construction hook.
            if (job is IJobStorageInjector injector)
                injector.InjectStorageServices(serviceProvider);
        }

        if (job is IJobIdReceiver idReceiver)
            idReceiver.ReceiveJobId((int)queueJob.Id);

        if (job is IJobAttemptReceiver attemptReceiver)
            attemptReceiver.ReceiveAttempt(queueJob.Attempts, queue.MaxAttempts);

        if (progress is not null)
        {
            string kind = JobKind.Of(job.GetType().Name);
            progress.Publish(new((int)queueJob.Id, kind, JobState.Running, null, null));

            if (job is IReportsProgress reporting)
                reporting.UseProgress(new JobProgressReporter(progress, (int)queueJob.Id, kind));
        }

        BackgroundWork.MarkFlow(_backgroundPause, hostStopping);

        try
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    // A pause can land between the reservation and this line.
                    await BackgroundWork.WaitWhilePausedAsync();
                    await HandleUnlessCutShortAsync(job);
                    return job;
                }
                catch (Exception ex)
                    when (ex is not (JobFailedException or OperationCanceledException)
                        && IsTransientSqliteError(ex)
                        && attempt < MaxTransientRetries
                    )
                {
                    int delay = TransientRetryBaseMs + Random.Shared.Next(TransientRetryJitterMs);

                    logger?.LogWarning(
                        "QueueWorker {Name} - {CurrentIndex}: Job {JobId} hit transient SQLite error (attempt {Attempt}/{Max}), retrying in {Delay}ms",
                        [name, CurrentIndex, queueJob.Id, attempt + 1, MaxTransientRetries, delay]
                    );

                    await Task.Delay(delay);
                }
            }
        }
        finally
        {
            scope?.Dispose();
        }
    }

    /// <summary>Ends as canceled when the host stop cut the job short, whatever the job made of that itself.</summary>
    private static async Task HandleUnlessCutShortAsync(IShouldQueue job)
    {
        const string CutShortMessage = "The server stopped before this job was complete.";

        try
        {
            await job.Handle();
        }
        catch (Exception failure) when (BackgroundWork.Current is { IsCutShort: true })
        {
            throw new OperationCanceledException(CutShortMessage, failure);
        }

        // A job that rewrote its own row is already queued for its next step.
        if (
            BackgroundWork.Current is { IsCutShort: true }
            && job is not ISelfRescheduling { RescheduledInPlace: true }
        )
            throw new OperationCanceledException(CutShortMessage);
    }

    private static bool IsTransientSqliteError(Exception ex)
    {
        for (Exception? current = ex; current != null; current = current.InnerException)
        {
            string typeName = current.GetType().Name;

            if (
                typeName is "SqliteException"
                && current.Message.Contains("is locked", StringComparison.OrdinalIgnoreCase)
            )
            {
                return true;
            }
        }

        return false;
    }

    public void Stop()
    {
        logger?.LogInformation(
            "QueueWorker {Name} - {CurrentIndex}: stopped",
            [name, CurrentIndex]
        );
        lock (_loopLock)
        {
            _isRunning = false;
            _stopCts.Cancel();
        }
    }

    public void StopWhenReady()
    {
        while (_currentJobId != null)
            Thread.Sleep(1000);

        Stop();
    }

    /// <summary>
    /// Fire-and-forget wrapper that schedules <see cref="StartAsync"/> on the
    /// thread pool. <see cref="QueueRunner"/> uses this from its synchronous
    /// spawn/lifecycle methods so it doesn't have to await each worker
    /// individually — workers run for the lifetime of the process.
    /// A worker whose loop is alive keeps it: a second loop would run a second job.
    /// </summary>
    public void Start()
    {
        lock (_loopLock)
        {
            if (_runTask is { IsCompleted: false } && !_stopCts.IsCancellationRequested)
                return;

            if (_stopCts.IsCancellationRequested)
                _stopCts = new();
            _isRunning = true;
            _runTask = RunLoopAfterAsync(_runTask, _stopCts.Token);
        }
    }

    private Task RunLoopAfterAsync(Task? previous, CancellationToken stopToken) =>
        Task.Run(async () =>
        {
            // If a prior loop is still winding down (Restart cancelled it while it
            // was mid-job), wait for it to exit before polling so two loops never
            // run concurrently on this instance. Bounded so a stuck job can't
            // deadlock the restart.
            if (previous is not null)
            {
                try
                {
                    await previous.WaitAsync(TimeSpan.FromSeconds(30));
                }
                catch (Exception)
                {
                    // Timed out or faulted — proceed; the old loop's token is
                    // already cancelled so it will not reserve new work.
                }
            }

            try
            {
                await StartAsync(stopToken);
            }
            catch (OperationCanceledException) when (stopToken.IsCancellationRequested)
            {
                // Stop() during the boot-stage wait (e.g. the HTTP→HTTPS host swap's
                // StopAll) is an orderly shutdown — logging it as a critical crash
                // painted every setup boot red.
            }
            catch (Exception ex)
            {
                logger?.LogCritical(
                    ex,
                    "QueueWorker {Name} - {CurrentIndex}: StartAsync crashed",
                    [name, CurrentIndex]
                );
            }
        });

    /// <summary>
    /// Cancels the current Stop signal and re-enters the poll loop. Used by
    /// <see cref="QueueRunner.Restart"/> so a stopped worker can go on without
    /// reconstructing the instance (preserving its DI scope and event handlers).
    /// </summary>
    public void Restart()
    {
        Stop();
        Start();
    }
}
