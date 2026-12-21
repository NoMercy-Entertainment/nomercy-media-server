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
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NoMercy.NmSystem.Configuration;
using NoMercy.NmSystem.Lifecycle;
using NoMercy.Queue.MediaServer;
using NoMercy.Tests.Queue.TestHelpers;
using NoMercyQueue;
using NoMercyQueue.Core;
using NoMercyQueue.Core.Interfaces;
using NoMercyQueue.Core.Models;
using NoMercyQueue.Workers;
using Xunit;

namespace NoMercy.Tests.Queue;

/// <summary>Pause on the dashboard means every queue stops, whatever it works on.</summary>
[Trait("Category", "Unit")]
public class ServerPauseTests
{
    private const string ServerKey = "server.paused";

    // How long a wrong worker gets to do what it must not do.
    private static readonly TimeSpan Window = TimeSpan.FromMilliseconds(250);

    private static readonly string[] EncoderKeys =
    [
        "queue.encoder.paused",
        "queue.encoder-gpu.paused",
        "queue.encoder-cpu.paused",
    ];

    private readonly TestQueueContextAdapter _context = new();
    private readonly MemoryStore _store = new();
    private readonly BackgroundPause _pause = new();

    private sealed class MemoryStore : IConfigurationStore
    {
        private readonly ConcurrentDictionary<string, string> _values = new();

        public string? GetValue(string key) => _values.GetValueOrDefault(key);

        public void SetValue(string key, string value) => _values[key] = value;

        public Task SetValueAsync(string key, string value, Guid? modifiedBy = null)
        {
            _values[key] = value;
            return Task.CompletedTask;
        }

        public bool HasKey(string key) => _values.ContainsKey(key);
    }

    public static TheoryData<string> RegisteredQueues() =>
        [.. ServiceRegistration.BuildQueueReadyStages(new RuntimeServerSettings()).Keys];

    private QueueRunner BuildRunner(string queue, CancellationToken hostStopping = default) =>
        new(
            _context,
            new() { WorkerCounts = new() { [queue] = 1 } },
            NullLoggerFactory.Instance,
            _store,
            hostStopping: hostStopping,
            backgroundPause: _pause
        );

    private static void Enqueue(QueueRunner runner, string queue, IShouldQueue job) =>
        runner.Queue.Enqueue(
            new QueueJobModel
            {
                Queue = queue,
                Payload = SerializationHelper.Serialize(job),
                AvailableAt = DateTime.UtcNow,
            }
        );

    private bool NothingIsTaken() =>
        !SpinWait.SpinUntil(
            () => _context.Jobs.Count == 0 || _context.Jobs.Any(job => job.ReservedAt is not null),
            Window
        );

    private static async Task<bool> EndsInTime(Task task) =>
        await Task.WhenAny(task, Task.Delay(QueueTestTiming.WaitWindow)) == task;

    private static bool BecomesTrue(Func<bool> condition) =>
        SpinWait.SpinUntil(condition, QueueTestTiming.WaitWindow);

    [Fact]
    public void RegisteredQueues_AreAllEleven() => RegisteredQueues().Should().HaveCount(11);

    [Theory]
    [MemberData(nameof(RegisteredQueues))]
    public async Task PauseAsync_NoQueueTakesAJob_UntilResume(string queue)
    {
        QueueRunner runner = BuildRunner(queue);
        await runner.Initialize();

        await runner.PauseAsync();
        Enqueue(runner, queue, new TestJob { Message = "waits for resume" });

        bool untouched = NothingIsTaken();
        bool reportedPaused = runner.IsPaused(queue);
        await runner.ResumeAsync();
        bool ranAfterResume = BecomesTrue(() => _context.Jobs.Count == 0);
        await runner.StopAll();

        untouched.Should().BeTrue($"'{queue}' must not take work while the server is paused");
        reportedPaused.Should().BeTrue();
        ranAfterResume.Should().BeTrue();
        runner.IsPaused(queue).Should().BeFalse();
    }

    [Fact]
    public async Task PauseAsync_ARunningJobStopsAtItsNextItem_UntilResume()
    {
        string key = Guid.NewGuid().ToString();
        CheckpointJob.Probe probe = CheckpointJob.Probes[key] = new();
        QueueRunner runner = BuildRunner(QueueNames.Library);
        await runner.Initialize();
        Enqueue(runner, QueueNames.Library, new CheckpointJob { ProbeKey = key });
        (await EndsInTime(probe.Started.Task)).Should().BeTrue();

        await runner.PauseAsync();
        probe.FirstItemDone.SetResult();
        Task first = await Task.WhenAny(probe.SecondItemStarted.Task, Task.Delay(Window));
        bool wentOn = first == probe.SecondItemStarted.Task;
        await runner.ResumeAsync();
        bool continued = await EndsInTime(probe.SecondItemStarted.Task);
        await runner.StopAll();

        wentOn.Should().BeFalse("a running job must wait between two items");
        continued.Should().BeTrue();
    }

    [Theory]
    [InlineData(CheckpointJob.StopReaction.Rethrows)]
    [InlineData(CheckpointJob.StopReaction.SkipsTheItem)]
    [InlineData(CheckpointJob.StopReaction.ReportsAnotherError)]
    public async Task HostStopWhilePaused_GivesTheWaitingJobBack_WithoutCostingAnAttempt(
        CheckpointJob.StopReaction onStop
    )
    {
        using CancellationTokenSource host = new();
        string key = Guid.NewGuid().ToString();
        CheckpointJob.Probe probe = CheckpointJob.Probes[key] = new();
        QueueRunner runner = BuildRunner(QueueNames.Library, host.Token);
        await runner.Initialize();
        Enqueue(runner, QueueNames.Library, new CheckpointJob { ProbeKey = key, OnStop = onStop });
        (await EndsInTime(probe.Started.Task)).Should().BeTrue();

        await runner.PauseAsync();
        probe.FirstItemDone.SetResult();
        await host.CancelAsync();

        BecomesTrue(() => _context.Jobs.All(job => job.ReservedAt is null)).Should().BeTrue();
        _context.FailedJobs.Should().BeEmpty("a stop is not a failure of the job");
        _context
            .Jobs.Should()
            .ContainSingle("the paused job must survive the stop")
            .Which.Attempts.Should()
            .Be(0);
    }

    [Fact]
    public async Task ResumeAsync_RepeatedPauses_LeaveOneLoopPerWorker()
    {
        QueueRunner runner = BuildRunner(QueueNames.EncoderCpu);
        await runner.Initialize();
        BecomesTrue(() => runner.GetActiveWorkerThreads().Count == 0).Should().BeTrue();

        for (int round = 0; round < 3; round++)
        {
            await runner.PauseAsync();
            await runner.ResumeAsync();
        }

        await ShouldRunOneJobAtATime(runner, EnqueueSlowJobs(runner));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ResumeAsync_AroundInitialize_AddsNoSecondWorker(bool resumeFirst)
    {
        QueueRunner runner = BuildRunner(QueueNames.EncoderCpu);
        // Waiting jobs, so an extra worker takes one at once instead of going to sleep.
        SlowProbeJob.Probe probe = EnqueueSlowJobs(runner);

        if (resumeFirst)
            await runner.ResumeAsync();
        await runner.Initialize();
        if (!resumeFirst)
            await runner.ResumeAsync();

        await ShouldRunOneJobAtATime(runner, probe);
    }

    private static SlowProbeJob.Probe EnqueueSlowJobs(QueueRunner runner)
    {
        string key = Guid.NewGuid().ToString();
        SlowProbeJob.Probe probe = SlowProbeJob.Probes[key] = new();

        for (int job = 0; job < 4; job++)
            Enqueue(
                runner,
                QueueNames.EncoderCpu,
                new SlowProbeJob { ProbeKey = key, QueueName = $"copy-{job}" }
            );

        return probe;
    }

    private static async Task ShouldRunOneJobAtATime(QueueRunner runner, SlowProbeJob.Probe probe)
    {
        (await EndsInTime(probe.Started.Task)).Should().BeTrue();
        bool overlapped = SpinWait.SpinUntil(() => Volatile.Read(ref probe.Runs) > 1, Window);
        probe.Finish.SetResult();
        await runner.StopAll();

        overlapped.Should().BeFalse("one worker may run only one job at a time");
    }

    [Fact]
    public async Task Start_OnAWorkerWithALiveLoop_KeepsThatLoop()
    {
        QueueWorker worker = new(new JobQueue(_context), QueueNames.File, backgroundPause: _pause);
        worker.Start();
        Task? first = worker.RunTask;

        worker.Start();
        Task? second = worker.RunTask;
        worker.Stop();

        second.Should().BeSameAs(first, "a resume must not add a second loop");
        (await EndsInTime(first!)).Should().BeTrue();
    }

    [Fact]
    public async Task Initialize_WithTheThreeOldFlags_StaysPausedOnEveryQueue()
    {
        foreach (string key in EncoderKeys)
            _store.SetValue(key, "true");
        QueueRunner runner = BuildRunner(QueueNames.Library);
        Enqueue(runner, QueueNames.Library, new TestJob { Message = "must not run" });

        await runner.Initialize();

        bool untouched = NothingIsTaken();
        await runner.StopAll();
        untouched.Should().BeTrue("the old pause of all three encoder queues was a full pause");
        runner.IsPaused(QueueNames.Library).Should().BeTrue();
    }

    [Fact]
    public async Task Initialize_WithOnlySomeOldFlags_IsNotPaused()
    {
        _store.SetValue(EncoderKeys[0], "true");
        QueueRunner runner = BuildRunner(QueueNames.Library);

        await runner.Initialize();
        await runner.StopAll();

        _pause.IsPaused.Should().BeFalse();
    }

    [Fact]
    public async Task PauseAsync_WritesTheServerFlagAndTheOldOnes_AndResumeClearsAll()
    {
        QueueRunner runner = BuildRunner(QueueNames.Library);
        await runner.Initialize();
        string[] keys = [ServerKey, .. EncoderKeys];

        await runner.PauseAsync();
        string?[] paused = [.. keys.Select(_store.GetValue)];
        await runner.ResumeAsync();
        string?[] resumed = [.. keys.Select(_store.GetValue)];
        await runner.StopAll();

        paused
            .Should()
            .OnlyContain(value => value == "true", "an older server must stay paused too");
        resumed.Should().OnlyContain(value => value == "false");
    }

    [Fact]
    public async Task PausedTime_DoesNotCountForTheJobLimit()
    {
        TimeSpan limit = TimeSpan.FromMilliseconds(100);
        string key = Guid.NewGuid().ToString();
        SlowProbeJob.Probe probe = SlowProbeJob.Probes[key] = new();
        using SemaphoreSlim slots = new(1);
        using CancellationTokenSource stop = new();
        JobQueue queue = new(_context);
        queue.Enqueue(
            new QueueJobModel
            {
                Queue = QueueNames.File,
                Payload = SerializationHelper.Serialize(new PausingJob { ProbeKey = key }),
                AvailableAt = DateTime.UtcNow,
            }
        );
        PausingJob.Pause = _pause;
        QueueWorker worker = new(
            queue,
            QueueNames.File,
            runLimits: new(limit, null, slots),
            backgroundPause: _pause
        );

        Task loop = Task.Run(() => worker.StartAsync(stop.Token));
        (await EndsInTime(probe.Started.Task)).Should().BeTrue();
        bool detachedWhilePaused = SpinWait.SpinUntil(() => slots.CurrentCount == 0, limit * 5);
        _pause.Resume();
        bool detachedAfterResume = BecomesTrue(() => slots.CurrentCount == 0);
        probe.Finish.SetResult();
        await stop.CancelAsync();
        await loop;

        detachedWhilePaused.Should().BeFalse("a paused job is not a slow job");
        detachedAfterResume.Should().BeTrue("the limit still works once the job runs again");
    }

    /// <summary>Pauses the server from inside, so the pause is there before any limit can run out.</summary>
    public class PausingJob : SlowProbeJob, IShouldQueue
    {
        internal static IBackgroundPause? Pause { get; set; }

        Task IShouldQueue.Handle()
        {
            Pause?.Pause();
            return Handle();
        }
    }
}
