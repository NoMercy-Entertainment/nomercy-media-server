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

using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NoMercy.Queue.MediaServer;
using NoMercy.Tests.Queue.TestHelpers;
using NoMercyQueue;
using NoMercyQueue.Core.Interfaces;
using NoMercyQueue.Core.Models;
using NoMercyQueue.Core.Resources;
using Xunit;

namespace NoMercy.Tests.Queue;

/// <summary>A slow but healthy job frees its worker and still ends with its own result (#722).</summary>
[Trait("Category", "Unit")]
public sealed class SlowJobKeepsRunningTests : IDisposable
{
    private const string FileQueue = "file";
    private static readonly TimeSpan WorkerLimit = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan TotalLimit = TimeSpan.FromMilliseconds(600);
    private static readonly TimeSpan ReaperCutoff = TimeSpan.FromMinutes(20);

    private readonly TestQueueContextAdapter _context = new();
    private readonly CancellationTokenSource _hostStopping = new();
    private readonly LogSignals _logs = new();
    private readonly List<SlowProbeJob.Probe> _probes = [];
    private QueueRunner? _runner;

    public void Dispose()
    {
        _runner?.StopAll();
        foreach (SlowProbeJob.Probe probe in _probes)
            probe.Finish.TrySetResult();
        _hostStopping.Dispose();
    }

    private async Task<QueueRunner> StartRunnerAsync(
        int maxDetached = 4,
        TimeSpan? totalLimit = null,
        IResourceBudget? budget = null,
        bool limited = true
    )
    {
        _runner = new(
            _context,
            new QueueConfiguration
            {
                WorkerCounts = new() { [FileQueue] = 1 },
                JobTimeouts = limited switch
                {
                    true => new() { [FileQueue] = WorkerLimit },
                    false => [],
                },
                DetachedJobTimeout = totalLimit,
                MaxDetachedJobs = maxDetached,
            },
            new LoggerFactory([_logs]),
            resourceBudget: budget,
            resourceAwareQueues: new HashSet<string> { FileQueue },
            hostStopping: _hostStopping.Token
        );
        await _runner.Initialize();
        return _runner;
    }

    private (SlowProbeJob.Probe Probe, QueueJobModel Row) Enqueue(
        QueueRunner runner,
        ResourceRequirement? requirement = null
    )
    {
        string key = Guid.NewGuid().ToString();
        SlowProbeJob.Probe probe = new();
        SlowProbeJob.Probes[key] = probe;
        _probes.Add(probe);

        QueueJobModel row = new()
        {
            Queue = FileQueue,
            Payload = SerializationHelper.Serialize(
                new SlowProbeJob
                {
                    QueueName = FileQueue,
                    ProbeKey = key,
                    ResourceRequirement = requirement,
                }
            ),
            AvailableAt = DateTime.UtcNow,
        };
        runner.Queue.Enqueue(row);
        return (probe, row);
    }

    private async Task<(SlowProbeJob.Probe Probe, QueueJobModel Row)> EnqueueDetachedAsync(
        QueueRunner runner
    )
    {
        (SlowProbeJob.Probe Probe, QueueJobModel Row) slow = Enqueue(runner);
        await Within(slow.Probe.Started.Task);
        (SlowProbeJob.Probe Probe, QueueJobModel Row) next = Enqueue(runner);
        await Within(next.Probe.Started.Task);
        Task nextRemoved = Removed(next.Row);
        next.Probe.Finish.SetResult();
        await Within(nextRemoved);
        return slow;
    }

    private static Task Within(Task task) => task.WaitAsync(QueueTestTiming.WaitWindow);

    private Task Removed(QueueJobModel row)
    {
        TaskCompletionSource signal = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _context.JobRemoved += job =>
        {
            if (job.Id == row.Id)
                signal.TrySetResult();
        };
        return signal.Task;
    }

    private Task Unreserved(QueueJobModel row)
    {
        TaskCompletionSource signal = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _context.JobUpdated += job =>
        {
            if (job.Id == row.Id && job.ReservedAt is null)
                signal.TrySetResult();
        };
        return signal.Task;
    }

    private StuckReservationReaperHostedService BuildReaper()
    {
        ServiceCollection services = new();
        services.AddSingleton<IQueueContext>(_context);
        return new(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            NullLogger<StuckReservationReaperHostedService>.Instance,
            TimeSpan.FromMinutes(3),
            ReaperCutoff
        );
    }

    [Fact]
    public async Task Worker_JobPassesWorkerLimit_RowStaysReservedWithoutASecondRun()
    {
        QueueRunner runner = await StartRunnerAsync();

        (SlowProbeJob.Probe probe, QueueJobModel row) = await EnqueueDetachedAsync(runner);

        row.ReservedAt.Should().NotBeNull();
        row.Attempts.Should().Be(1);
        _context.FailedJobs.Should().BeEmpty();
        probe.Runs.Should().Be(1);
    }

    [Fact]
    public async Task DetachedRun_Succeeds_RowIsDeleted()
    {
        QueueRunner runner = await StartRunnerAsync();
        (SlowProbeJob.Probe probe, QueueJobModel row) = await EnqueueDetachedAsync(runner);
        Task removed = Removed(row);

        probe.Finish.SetResult();

        await Within(removed);
        _context.FailedJobs.Should().BeEmpty();
        probe.Runs.Should().Be(1);
    }

    [Fact]
    public async Task DetachedRun_Throws_RowGoesBackForRetryWithItsAttemptSpent()
    {
        QueueRunner runner = await StartRunnerAsync();
        (SlowProbeJob.Probe probe, QueueJobModel row) = await EnqueueDetachedAsync(runner);
        Task unreserved = Unreserved(row);

        probe.Finish.SetException(new InvalidOperationException("test failure"));

        await Within(unreserved);
        row.Attempts.Should().Be(1);
        row.AvailableAt.Should().BeAfter(DateTime.UtcNow);
    }

    [Fact]
    public async Task DetachedRun_CanceledByHostStop_ReservationIsReleasedWithItsAttempt()
    {
        QueueRunner runner = await StartRunnerAsync();
        (SlowProbeJob.Probe probe, QueueJobModel row) = await EnqueueDetachedAsync(runner);
        Task unreserved = Unreserved(row);

        await _hostStopping.CancelAsync();
        probe.Finish.SetException(new OperationCanceledException());

        await Within(unreserved);
        row.Attempts.Should().Be(0);
        _context.FailedJobs.Should().BeEmpty();
    }

    [Fact]
    public async Task DetachedRun_PassesTotalLimit_IsFailedOnceAndItsLateResultIsIgnored()
    {
        Task ignored = _logs.Seen("its result is ignored");
        QueueRunner runner = await StartRunnerAsync(totalLimit: TotalLimit);
        (SlowProbeJob.Probe probe, QueueJobModel row) = Enqueue(runner);
        Task removed = Removed(row);

        await Within(removed);
        _context.FailedJobs.Should().ContainSingle().Which.ParentJobId.Should().Be(row.Id);

        probe.Finish.SetException(new InvalidOperationException("late failure"));

        await Within(ignored);
        _context.FailedJobs.Should().ContainSingle();
        _context.Jobs.Should().BeEmpty();
        probe.Runs.Should().Be(1);
    }

    [Fact]
    public async Task Reaper_RowOfALiveRunPastTheCutoff_OnlyTheRowNobodyRunsIsReclaimed()
    {
        QueueRunner runner = await StartRunnerAsync();
        (_, QueueJobModel live) = await EnqueueDetachedAsync(runner);
        live.ReservedAt = DateTime.UtcNow - ReaperCutoff - TimeSpan.FromMinutes(5);
        QueueJobModel dead = new()
        {
            Queue = "music",
            Payload = "{}",
            Attempts = 1,
            ReservedAt = live.ReservedAt,
        };
        _context.AddJob(dead);

        await BuildReaper().ReapOnceAsync(CancellationToken.None);

        live.ReservedAt.Should().NotBeNull();
        dead.ReservedAt.Should().BeNull();
    }

    [Fact]
    public async Task Reaper_LiveRunOnAQueueWithoutALimit_IsReclaimedOnlyPastTheTotalLimit()
    {
        QueueRunner runner = await StartRunnerAsync(limited: false);
        (SlowProbeJob.Probe probe, QueueJobModel row) = Enqueue(runner);
        await Within(probe.Started.Task);
        StuckReservationReaperHostedService reaper = BuildReaper();

        row.ReservedAt = DateTime.UtcNow - StuckReservationReaperHostedService.DetachedJobTimeout;
        await reaper.ReapOnceAsync(CancellationToken.None);
        row.ReservedAt.Should().NotBeNull();

        await runner.StopAll();
        row.ReservedAt =
            DateTime.UtcNow
            - StuckReservationReaperHostedService.DetachedJobTimeout
            - ReaperCutoff
            - TimeSpan.FromMinutes(1);
        await reaper.ReapOnceAsync(CancellationToken.None);
        row.ReservedAt.Should().BeNull();
    }

    [Fact]
    public async Task Worker_DetachedBoundReached_WaitsForItsOwnJobUntilASlotFrees()
    {
        Task waiting = _logs.Seen("the worker stays with it");
        QueueRunner runner = await StartRunnerAsync(maxDetached: 1);
        (SlowProbeJob.Probe first, _) = Enqueue(runner);
        (SlowProbeJob.Probe second, _) = Enqueue(runner);
        (SlowProbeJob.Probe third, QueueJobModel thirdRow) = Enqueue(runner);

        await Within(waiting);
        second.Started.Task.IsCompleted.Should().BeTrue();
        third.Started.Task.IsCompleted.Should().BeFalse();
        thirdRow.ReservedAt.Should().BeNull();

        first.Finish.SetResult();

        await Within(third.Started.Task);
        second.Finish.Task.IsCompleted.Should().BeFalse();
    }

    [Fact]
    public async Task Worker_EveryDetachedRunHangs_QueueMovesOnPastTheTotalLimit()
    {
        QueueRunner runner = await StartRunnerAsync(maxDetached: 1, totalLimit: TotalLimit);
        Enqueue(runner);
        Enqueue(runner);
        Enqueue(runner);
        (SlowProbeJob.Probe last, _) = Enqueue(runner);

        await Within(last.Started.Task);
    }

    [Fact]
    public async Task DetachedRun_HoldsALease_LeaseAndBusyCountLastUntilTheRunEnds()
    {
        ResourceLease lease = new("lease", null, GpuSlots: 0, CpuThreads: 1);
        TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Mock<IResourceBudget> budget = new();
        budget
            .Setup(b => b.TryAcquire(It.IsAny<ResourceRequirement>(), It.IsAny<TimeSpan>()))
            .Returns(lease);
        budget.Setup(b => b.Release(lease)).Callback(() => released.TrySetResult());
        QueueRunner runner = await StartRunnerAsync(budget: budget.Object);

        (SlowProbeJob.Probe probe, _) = Enqueue(runner, new(null, GpuSlots: 0, CpuThreads: 1));
        (SlowProbeJob.Probe next, _) = Enqueue(runner);
        await Within(next.Started.Task);

        budget.Verify(b => b.Release(lease), Times.Never);
        runner.CountWorkersProcessingJob(name => name == FileQueue).Should().Be(2);

        probe.Finish.SetResult();

        await Within(released.Task);
        budget.Verify(b => b.Release(lease), Times.Once);
    }

    private sealed class LogSignals : ILoggerProvider, ILogger
    {
        private readonly List<(string Text, TaskCompletionSource Signal)> _expected = [];

        public Task Seen(string text)
        {
            TaskCompletionSource signal = new(TaskCreationOptions.RunContinuationsAsynchronously);
            _expected.Add((text, signal));
            return signal.Task;
        }

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        )
        {
            string message = formatter(state, exception);
            foreach ((string text, TaskCompletionSource signal) in _expected)
            {
                if (message.Contains(text, StringComparison.Ordinal))
                    signal.TrySetResult();
            }
        }

        public void Dispose() { }
    }
}
