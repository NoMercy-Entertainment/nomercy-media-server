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

using System.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using NoMercy.Encoder.Execution;
using NoMercy.Encoder.Infrastructure;
using NoMercy.NmSystem.Lifecycle;

namespace NoMercy.Tests.Encoder.Infrastructure;

/// <summary>
/// Real child processes: a server pause must stop what a queue job runs and must
/// never reach what playback runs.
/// </summary>
public class ProcessRunnerBackgroundPauseTests
{
    private static readonly TimeSpan ShortTimeout = TimeSpan.FromMilliseconds(300);
    private static readonly TimeSpan SafetyNet = TestDeadlines.SafetyNet;

    private readonly BackgroundPause _pause = new();
    private readonly ProcessRunner _runner;

    public ProcessRunnerBackgroundPauseTests()
    {
        IProcessSuspender suspender;
        if (OperatingSystem.IsWindows())
            suspender = new WindowsProcessSuspender();
        else
            suspender = new UnixProcessSuspender();
        _runner = new(
            NullLogger<ProcessRunner>.Instance,
            new ProcessThrottle(NullLogger<ProcessThrottle>.Instance, suspender)
        );
    }

    private static async Task<ProcessResult> InBackgroundJob(
        IBackgroundPause pause,
        Func<Task<ProcessResult>> run,
        CancellationToken hostStopping = default
    )
    {
        BackgroundWork.MarkFlow(pause, hostStopping);
        return await run();
    }

    private Task<ProcessResult> RunChild(
        Action<int> onStarted,
        int seconds = 60,
        TimeSpan? timeout = null,
        CancellationToken ct = default
    ) =>
        _runner.RunAsync(
            OperatingSystem.IsWindows() switch
            {
                true => "ping",
                false => "sleep",
            },
            OperatingSystem.IsWindows() switch
            {
                true =>
                [
                    "-n",
                    (seconds + 1).ToString(),
                    "127.0.0.1",
                ],
                false => [seconds.ToString()],
            },
            timeout ?? TimeSpan.FromMinutes(5),
            cancellationToken: ct,
            onProcessStarted: onStarted
        );

    private static bool IsFrozen(int processId)
    {
        if (!OperatingSystem.IsWindows())
            return File.ReadAllText($"/proc/{processId}/stat").Split(") ")[1].StartsWith('T');

        using Process process = Process.GetProcessById(processId);
        return process
            .Threads.Cast<ProcessThread>()
            .All(thread =>
                thread.ThreadState == System.Diagnostics.ThreadState.Wait
                && thread.WaitReason == ThreadWaitReason.Suspended
            );
    }

    // The kernel stops a process a moment after the signal is sent.
    private static bool BecomesFrozen(int processId) =>
        SpinWait.SpinUntil(() => IsFrozen(processId), SafetyNet);

    private static async Task EndAsync(Task run, CancellationTokenSource stop)
    {
        await stop.CancelAsync();
        Func<Task> act = () => run.WaitAsync(SafetyNet);
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task Pause_WhileAJobRunsAProcess_FreezesIt_AndResumeLetsItFinish()
    {
        int pid = 0;
        Task<ProcessResult> run = InBackgroundJob(_pause, () =>
            RunChild(id => pid = id, seconds: 1)
        );

        _pause.Pause();
        BecomesFrozen(pid).Should().BeTrue("a pause must stop the process of every queue job");
        run.IsCompleted.Should().BeFalse();

        _pause.Resume();
        (await run.WaitAsync(SafetyNet)).ExitCode.Should().Be(0);
    }

    [Fact]
    public async Task RunAsync_InAJobWhilePaused_StartsTheProcessOnlyAfterResume()
    {
        using CancellationTokenSource stop = new();
        TaskCompletionSource<int> started = new();
        _pause.Pause();

        Task<ProcessResult> run = InBackgroundJob(_pause, () =>
            RunChild(id => started.TrySetResult(id), ct: stop.Token)
        );

        bool startedWhilePaused = started.Task.IsCompleted;
        _pause.Resume();
        await started.Task.WaitAsync(SafetyNet);
        await EndAsync(run, stop);
        startedWhilePaused.Should().BeFalse("no new process may start while paused");
    }

    [Fact]
    public async Task Pause_InTheMomentAProcessStarts_StillFreezesIt()
    {
        using CancellationTokenSource stop = new();
        int pid = 0;
        Task<ProcessResult> run = InBackgroundJob(_pause, () =>
            RunChild(
                id =>
                {
                    pid = id;
                    _pause.Pause();
                },
                ct: stop.Token
            )
        );

        bool frozen = BecomesFrozen(pid);
        await EndAsync(run, stop);

        frozen.Should().BeTrue("the process started after the wait and before the freeze");
    }

    [Fact]
    public async Task Timeout_DoesNotCountPausedTime_AndStillKillsAfterResume()
    {
        Task<ProcessResult> run = InBackgroundJob(_pause, () =>
            RunChild(_ => _pause.Pause(), timeout: ShortTimeout)
        );

        Task first = await Task.WhenAny(run, Task.Delay(ShortTimeout * 4));
        bool endedWhilePaused = first == run;

        _pause.Resume();
        Func<Task> act = () => run.WaitAsync(SafetyNet);
        await act.Should().ThrowAsync<TimeoutException>().WithMessage("*wall-clock timeout*");
        endedWhilePaused.Should().BeFalse("a frozen process must not run out of time");
    }

    [Fact]
    public async Task Pause_LeavesAProcessOutsideTheQueueAlone()
    {
        using CancellationTokenSource stop = new();
        _pause.Pause();
        int pid = 0;

        Task<ProcessResult> playback = RunChild(id => pid = id, ct: stop.Token);

        pid.Should().BePositive("playback starts its process at once, paused or not");
        IsFrozen(pid).Should().BeFalse();
        _pause.Resume();
        _pause.Pause();
        IsFrozen(pid).Should().BeFalse();
        await EndAsync(playback, stop);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StopWhilePaused_EndsTheFrozenProcessAtOnce(bool stopTheHost)
    {
        using CancellationTokenSource stop = new();
        int pid = 0;
        BackgroundWork? work = null;
        Task<ProcessResult> run = InBackgroundJob(
            _pause,
            () =>
            {
                work = BackgroundWork.Current;
                return RunChild(
                    id => pid = id,
                    ct: stopTheHost switch
                    {
                        true => default,
                        false => stop.Token,
                    }
                );
            },
            stopTheHost switch
            {
                true => stop.Token,
                false => default,
            }
        );
        _pause.Pause();
        Stopwatch elapsed = Stopwatch.StartNew();

        await stop.CancelAsync();
        Task ended = await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(4)));
        TimeSpan took = elapsed.Elapsed;

        if (ended != run)
            using (Process leftover = Process.GetProcessById(pid))
                leftover.Kill(entireProcessTree: true);

        ended
            .Should()
            .Be(
                run,
                $"a frozen process cannot react to a polite stop, waited {took.TotalSeconds}s"
            );
        await run.ContinueWith(task => task.IsCanceled.Should().BeTrue());
        (work is { IsCutShort: true })
            .Should()
            .Be(stopTheHost, "the queue keeps a job whose process the host stop ended");
    }
}
