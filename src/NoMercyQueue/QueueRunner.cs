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

using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NoMercy.NmSystem.Lifecycle;
using NoMercyQueue.Core;
using NoMercyQueue.Core.Interfaces;
using NoMercyQueue.Core.Models;
using NoMercyQueue.Core.Progress;
using NoMercyQueue.Core.Resources;
using NoMercyQueue.Workers;

namespace NoMercyQueue;

public class QueueRunner
{
    private sealed class WorkerEntry
    {
        public int Count { get; set; }
        public List<QueueWorker> WorkerInstances { get; } = [];

        // Lowered away while busy: they finish their job, take no new one, and no longer count.
        public List<QueueWorker> RetiredInstances { get; } = [];
        public CancellationTokenSource Cts { get; set; } = new();
        public bool IsUpdating { get; set; }

        public SemaphoreSlim DetachSlots { get; }
        public int DetachedRuns => _maxDetachedJobs - DetachSlots.CurrentCount;

        private readonly int _maxDetachedJobs;

        public WorkerEntry(int count, int maxDetachedJobs)
        {
            Count = count;
            _maxDetachedJobs = maxDetachedJobs;
            DetachSlots = new(maxDetachedJobs);
        }
    }

    private readonly object _workersLock = new();

    private readonly Dictionary<string, WorkerEntry> _workers;

    private volatile bool _isInitialized;

    private readonly ConcurrentDictionary<string, Thread> _activeWorkerThreads = new();

    private readonly JobQueue _jobQueue;
    public readonly JobDispatcher Dispatcher;
    private readonly IConfigurationStore? _configurationStore;
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<QueueRunner> _logger;
    private readonly IServiceScopeFactory? _scopeFactory;
    private readonly NoMercy.NmSystem.Lifecycle.IServerPhaseTracker? _phaseTracker;
    private readonly IResourceBudget? _resourceBudget;
    private readonly IReadOnlySet<string> _resourceAwareQueues;
    private readonly IWorkerActivityGate? _activityGate;
    private readonly CancellationToken _hostStopping;
    private readonly IJobProgressPublisher? _progress;
    private readonly IBackgroundPause _backgroundPause;

    // Initialize() comes from several boot paths that can overlap, also with a pause
    // or a resume; one at a time, or two of them each spawn a set of workers.
    private readonly SemaphoreSlim _startOrPauseChange = new(1, 1);

    private const string ServerPausedKey = "server.paused";

    // All an older server knows. Still written, so a downgrade stays paused.
    private static readonly string[] EncoderPausedKeys =
    [
        $"queue.{QueueNames.Encoder}.paused",
        $"queue.{QueueNames.EncoderGpu}.paused",
        $"queue.{QueueNames.EncoderCpu}.paused",
    ];
    private readonly IReadOnlyDictionary<string, TimeSpan> _jobTimeouts;
    private readonly TimeSpan? _detachedJobTimeout;
    private readonly IReadOnlyDictionary<
        string,
        NoMercy.NmSystem.Lifecycle.BootStage
    > _queueReadyStages;

    /// <summary>
    /// Static accessor for non-DI code paths (jobs, logic classes).
    /// Set during DI registration, before Initialize() is called.
    /// </summary>
    public static QueueRunner? Current { get; private set; }

    /// <summary>
    /// Exposes the underlying <see cref="JobQueue"/> for coordinator jobs that
    /// need to enqueue continuation work without going through the dispatcher's
    /// deduplication path.
    /// </summary>
    public JobQueue Queue => _jobQueue;

    public QueueRunner(
        IQueueContext queueContext,
        QueueConfiguration configuration,
        ILoggerFactory loggerFactory,
        IConfigurationStore? configurationStore = null,
        IServiceScopeFactory? scopeFactory = null,
        NoMercy.NmSystem.Lifecycle.IServerPhaseTracker? phaseTracker = null,
        IResourceBudget? resourceBudget = null,
        IReadOnlySet<string>? resourceAwareQueues = null,
        IWorkerActivityGate? activityGate = null,
        IReadOnlyDictionary<string, NoMercy.NmSystem.Lifecycle.BootStage>? queueReadyStages = null,
        CancellationToken hostStopping = default,
        IJobProgressPublisher? progress = null,
        IBackgroundPause? backgroundPause = null
    )
    {
        _hostStopping = hostStopping;
        _progress = progress;
        _backgroundPause = backgroundPause ?? new BackgroundPause();
        _jobTimeouts = configuration.JobTimeouts;
        _detachedJobTimeout = configuration.DetachedJobTimeout;
        _loggerFactory = loggerFactory;
        _configurationStore = configurationStore;
        _scopeFactory = scopeFactory;
        _phaseTracker = phaseTracker;
        _resourceBudget = resourceBudget;
        _resourceAwareQueues = resourceAwareQueues ?? new HashSet<string>();
        _activityGate = activityGate;
        _queueReadyStages = queueReadyStages
            ?? new Dictionary<string, NoMercy.NmSystem.Lifecycle.BootStage>();
        _logger = loggerFactory.CreateLogger<QueueRunner>();
        _jobQueue = new(
            queueContext,
            configuration.MaxAttempts,
            loggerFactory.CreateLogger<JobQueue>()
        );
        Dispatcher = new(_jobQueue, loggerFactory.CreateLogger<JobDispatcher>());

        _workers = new();
        foreach (KeyValuePair<string, int> entry in configuration.WorkerCounts)
        {
            _workers[entry.Key] = new(entry.Value, configuration.MaxDetachedJobs);
        }

        _logger.LogInformation(
            "QueueRunner constructed with WorkerCounts: {Counts}",
            string.Join(", ", configuration.WorkerCounts.Select(kvp => $"{kvp.Key}={kvp.Value}"))
        );

        Current = this;
    }

    public async Task Initialize()
    {
        await _startOrPauseChange.WaitAsync();
        try
        {
            if (_isInitialized)
            {
                _logger.LogDebug("QueueRunner.Initialize() skipped — already initialized");
                return;
            }

            _isInitialized = true;
            SpawnAllWorkers();
        }
        finally
        {
            _startOrPauseChange.Release();
        }
    }

    private void SpawnAllWorkers()
    {
        _jobQueue.ResetAllReservedJobs();

        // Before the first worker exists, so none can take a job in between.
        if (IsPersistedPaused())
        {
            _backgroundPause.Pause();
            _logger.LogInformation("Background work stays paused from before the restart");
        }

        int workerCount = 0;
        Dictionary<string, int> spawnedPerQueue = new();
        foreach (KeyValuePair<string, WorkerEntry> keyValuePair in _workers)
        {
            int target = keyValuePair.Value.Count;
            for (int i = 0; i < target; i++)
            {
                SpawnWorkerThread(keyValuePair.Key);
                workerCount++;
            }
            spawnedPerQueue[keyValuePair.Key] = target;
        }

        _logger.LogInformation(
            "Queue workers spawned per queue: {Counts} (total {Total})",
            [
                string.Join(", ", spawnedPerQueue.Select(kvp => $"{kvp.Key}={kvp.Value}")),
                workerCount,
            ]
        );

        // Signal that queue workers are ready, allowing cron jobs to start execution
        CronWorker.SignalQueueWorkersReady();
    }

    private void SpawnWorkerThread(string name)
    {
        // Added here, not on the new thread: a resume counts the workers at any moment.
        QueueWorker worker = AddWorker(name);
        string threadKey = $"{name}-{Guid.NewGuid():N}";
        Thread thread = new(() =>
        {
            try
            {
                worker.Start();
            }
            catch (Exception ex)
            {
                _logger.LogError("Worker {Name} crashed: {Message}", [name, ex.Message]);
            }
            finally
            {
                _activeWorkerThreads.TryRemove(threadKey, out _);
            }
        })
        {
            IsBackground = true,
            Name = $"QueueWorker-{threadKey}",
            Priority = ThreadPriority.Lowest,
        };

        _activeWorkerThreads.TryAdd(threadKey, thread);
        thread.Start();
    }

    private QueueWorker AddWorker(string name)
    {
        IResourceBudget? budget = _resourceAwareQueues.Contains(name) switch
        {
            true => _resourceBudget,
            false => null,
        };

        QueueWorker queueWorkerInstance = new(
            _jobQueue,
            name: name,
            runner: this,
            logger: _loggerFactory.CreateLogger<QueueWorker>(),
            scopeFactory: _scopeFactory,
            phaseTracker: _phaseTracker,
            resourceBudget: budget,
            resourceAwareQueues: _resourceAwareQueues,
            activityGate: _activityGate,
            readyStage: _queueReadyStages.GetValueOrDefault(
                name,
                NoMercy.NmSystem.Lifecycle.BootStage.All
            ),
            hostStopping: _hostStopping,
            runLimits: true switch
            {
                _ when _jobTimeouts.TryGetValue(name, out TimeSpan limit) => new(
                    limit,
                    _detachedJobTimeout,
                    _workers[name].DetachSlots
                ),
                _ => null,
            },
            progress: _progress,
            backgroundPause: _backgroundPause
        );

        queueWorkerInstance.WorkCompleted += QueueWorkerCompleted(name, queueWorkerInstance);

        lock (_workersLock)
        {
            _workers[name].WorkerInstances.Add(queueWorkerInstance);
        }

        return queueWorkerInstance;
    }

    #region MyRegion

    public Task Start(string name)
    {
        List<QueueWorker> snapshot;
        lock (_workersLock)
        {
            snapshot = [.. _workers[name].WorkerInstances];
        }

        foreach (QueueWorker workerInstance in snapshot)
            workerInstance.Start();

        // Self-heal: if this queue somehow has fewer live instances than its
        // configured target (for example after a crash/dispose path), spawn the
        // missing workers here instead of leaving Resume/Start as a no-op.
        UpdateRunningWorkerCounts(name);

        return Task.CompletedTask;
    }

    public Task StartAll()
    {
        List<string> keys;
        lock (_workersLock)
        {
            keys = [.. _workers.Keys];
        }

        foreach (string key in keys)
            Start(key);

        return Task.CompletedTask;
    }

    public Task Stop(string name)
    {
        List<QueueWorker> snapshot;
        lock (_workersLock)
        {
            snapshot = [.. _workers[name].WorkerInstances];
        }

        foreach (QueueWorker workerInstance in snapshot)
            workerInstance.Stop();

        return Task.CompletedTask;
    }

    public Task StopAll()
    {
        List<string> keys;
        lock (_workersLock)
        {
            keys = [.. _workers.Keys];
        }

        foreach (string key in keys)
            Stop(key);

        return Task.CompletedTask;
    }

    public Task Restart(string name)
    {
        List<QueueWorker> snapshot;
        lock (_workersLock)
        {
            snapshot = [.. _workers[name].WorkerInstances];
        }

        foreach (QueueWorker workerInstance in snapshot)
            workerInstance.Restart();

        return Task.CompletedTask;
    }

    public Task RestartAll()
    {
        List<string> keys;
        lock (_workersLock)
        {
            keys = [.. _workers.Keys];
        }

        foreach (string key in keys)
            Restart(key);

        return Task.CompletedTask;
    }

    /// <summary>Holds every queue and every running job until <see cref="ResumeAsync"/>, across restarts.</summary>
    public async Task PauseAsync()
    {
        await _startOrPauseChange.WaitAsync();
        try
        {
            _backgroundPause.Pause();
            await PersistPausedAsync(true);
        }
        finally
        {
            _startOrPauseChange.Release();
        }
    }

    public async Task ResumeAsync()
    {
        await _startOrPauseChange.WaitAsync();
        try
        {
            _backgroundPause.Resume();
            // Brings back a worker whose loop died; a live loop is left alone.
            if (_isInitialized)
                await StartAll();
            await PersistPausedAsync(false);
        }
        finally
        {
            _startOrPauseChange.Release();
        }
    }

    private async Task PersistPausedAsync(bool paused)
    {
        if (_configurationStore is null)
            return;

        foreach (string key in (string[])[ServerPausedKey, .. EncoderPausedKeys])
            await _configurationStore.SetValueAsync(
                key,
                paused switch
                {
                    true => "true",
                    false => "false",
                }
            );
    }

    private bool IsPersistedPaused() =>
        IsSet(ServerPausedKey) || EncoderPausedKeys.All(key => IsSet(key));

    private bool IsSet(string key) =>
        _configurationStore?.HasKey(key) == true
        && string.Equals(
            _configurationStore.GetValue(key),
            "true",
            StringComparison.OrdinalIgnoreCase
        );

    /// <summary>Whether <paramref name="name"/> takes no work: paused, or held at startup.</summary>
    public bool IsPaused(string name)
    {
        // A queue whose ready stage extends beyond BootStage.All (the encoder
        // queues, which also wait on Hardware detection) reports as paused while
        // that extra stage is still pending. This surfaces the startup hold in
        // the dashboard without persisting it as a user-initiated pause.
        if (
            _queueReadyStages.TryGetValue(name, out NoMercy.NmSystem.Lifecycle.BootStage readyStage)
        )
        {
            NoMercy.NmSystem.Lifecycle.BootStage extra =
                readyStage & ~NoMercy.NmSystem.Lifecycle.BootStage.All;
            if (
                extra != NoMercy.NmSystem.Lifecycle.BootStage.None
                && _phaseTracker is { } pt
                && !pt.IsComplete(extra)
            )
                return true;
        }

        return _backgroundPause.IsPaused;
    }

    #endregion


    private WorkCompletedEventHandler QueueWorkerCompleted(string name, QueueWorker instance)
    {
        return (_, _) =>
        {
            lock (_workersLock)
            {
                if (!ShouldRemoveWorker(name))
                    return;

                instance.Stop();
                _workers[name].WorkerInstances.Remove(instance);
            }
        };
    }

    private bool ShouldRemoveWorker(string name)
    {
        return _workers[name].WorkerInstances.Count > _workers[name].Count;
    }

    private void UpdateRunningWorkerCounts(string name)
    {
        int spawned;
        int targetCount;
        CancellationToken token;
        lock (_workersLock)
        {
            if (ShouldRemoveWorker(name))
                return;
            spawned = _workers[name].WorkerInstances.Count;
            targetCount = _workers[name].Count;
            token = _workers[name].Cts.Token;
        }

        Task workerTask = Task.Run(
            async () =>
            {
                while (spawned < targetCount)
                {
                    bool isUpdating;
                    lock (_workersLock)
                    {
                        isUpdating = _workers[name].IsUpdating;
                    }

                    if (isUpdating || spawned >= targetCount)
                        break;

                    SpawnWorkerThread(name);
                    spawned += 1;

                    await Task.Delay(100, token);
                }
            },
            token
        );

        workerTask.ContinueWith(
            t =>
                _logger.LogError(
                    "UpdateRunningWorkerCounts for {Name} failed: {Message}",
                    [name, t.Exception?.GetBaseException().Message]
                ),
            TaskContinuationOptions.OnlyOnFaulted
        );
    }

    public async Task<bool> SetWorkerCount(string name, int max, Guid? userId)
    {
        bool exists;
        lock (_workersLock)
        {
            exists = _workers.ContainsKey(name);
            if (exists && _workers[name].Count == max)
                return true;
        }

        if (!exists)
            return false;

        if (_configurationStore is not null)
        {
            await _configurationStore.SetValueAsync($"{name}Runners", max.ToString(), userId);
        }

        _logger.LogInformation("Setting queue {Name} to {Max} workers", [name, max]);

        CancellationToken token;
        lock (_workersLock)
        {
            WorkerEntry entry = _workers[name];
            entry.IsUpdating = true;
            entry.Cts.Cancel();
            entry.Count = max;
            entry.Cts = new();
            token = entry.Cts.Token;
            RetireExcessWorkers(entry);
        }

        await Task.Run(
            () =>
            {
                lock (_workersLock)
                {
                    _workers[name].IsUpdating = false;
                }
                UpdateRunningWorkerCounts(name);
            },
            token
        );

        return true;
    }

    /// <summary>Stops the workers above the new count at once, idle ones first, so a stuck one stops counting.</summary>
    private static void RetireExcessWorkers(WorkerEntry entry)
    {
        entry.RetiredInstances.RemoveAll(worker => !worker.IsProcessingJob);

        int excess = entry.WorkerInstances.Count - entry.Count;
        if (excess <= 0)
            return;

        List<QueueWorker> retired =
        [
            .. entry.WorkerInstances.OrderBy(worker => worker.IsProcessingJob).Take(excess),
        ];

        foreach (QueueWorker worker in retired)
        {
            entry.WorkerInstances.Remove(worker);
            if (worker.IsProcessingJob)
                entry.RetiredInstances.Add(worker);
            worker.Stop();
        }
    }

    public int GetWorkerIndex(string name, QueueWorker queueWorker)
    {
        lock (_workersLock)
        {
            return _workers[name].WorkerInstances.IndexOf(queueWorker);
        }
    }

    public IReadOnlyDictionary<string, Thread> GetActiveWorkerThreads()
    {
        return _activeWorkerThreads;
    }

    /// <summary>
    /// Counts worker instances that are *currently processing a job*
    /// (i.e. <see cref="QueueWorker.IsProcessingJob"/> is true) under
    /// queue names matched by <paramref name="namePredicate"/>, plus the jobs
    /// that run on without their worker.
    ///
    /// <para>This is what callers asking "is the queue busy?" actually
    /// want — <see cref="GetActiveWorkerThreads"/> reports every spawned
    /// thread for its lifetime, including workers blocked on
    /// <c>queue.ReserveJob</c> waiting for the next item, which over-
    /// counts dramatically.</para>
    /// </summary>
    public int CountWorkersProcessingJob(Func<string, bool> namePredicate)
    {
        int count = 0;
        lock (_workersLock)
        {
            foreach (KeyValuePair<string, WorkerEntry> entry in _workers)
            {
                if (!namePredicate(entry.Key))
                    continue;
                count += entry.Value.DetachedRuns;
                foreach (QueueWorker worker in entry.Value.WorkerInstances)
                    if (worker.IsProcessingJob)
                        count++;
                foreach (QueueWorker worker in entry.Value.RetiredInstances)
                    if (worker.IsProcessingJob)
                        count++;
            }
        }
        return count;
    }
}
