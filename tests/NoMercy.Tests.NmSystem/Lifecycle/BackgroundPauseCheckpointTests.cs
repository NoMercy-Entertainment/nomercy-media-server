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
using NoMercy.NmSystem.Dto;
using NoMercy.NmSystem.FFProbe;
using NoMercy.NmSystem.Lifecycle;
using NoMercy.Storage.Drivers.Local;
using Xunit;

namespace NoMercy.Tests.NmSystem.Lifecycle;

/// <summary>Where a queue job waits for a server pause, and that nothing else ever does.</summary>
public sealed class BackgroundPauseCheckpointTests : IDisposable
{
    private static readonly TimeSpan Window = TimeSpan.FromMilliseconds(250);

    private readonly BackgroundPause _pause = new();
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("nm-pause-");

    public BackgroundPauseCheckpointTests()
    {
        _root.CreateSubdirectory("Some Title (2020)");
        File.WriteAllText(Path.Combine(_root.FullName, "Some.Title.2020.mkv"), "x");
    }

    public void Dispose() => _root.Delete(recursive: true);

    private static async Task<T> InBackgroundJob<T>(
        IBackgroundPause pause,
        Func<Task<T>> run,
        CancellationToken hostStopping = default
    )
    {
        BackgroundWork.MarkFlow(pause, hostStopping);
        return await run();
    }

    private static async Task<bool> EndsWithin(Task task, TimeSpan limit) =>
        await Task.WhenAny(task, Task.Delay(limit)) == task;

    private string MissingFile => Path.Combine(_root.FullName, "missing.mkv");

    [Fact]
    public async Task PausableClock_StandsStillDuringAPause_AndFiresAfterResume()
    {
        using CancellationTokenSource limit = new(
            TimeSpan.FromMilliseconds(100),
            new PausableClock(_pause)
        );
        _pause.Pause();

        await Task.Delay(Window);
        bool firedWhilePaused = limit.IsCancellationRequested;
        _pause.Resume();
        bool firedAfterResume = await EndsWithin(
            Task.Delay(Timeout.InfiniteTimeSpan, limit.Token),
            TestDeadlines.SafetyNet
        );

        firedWhilePaused.Should().BeFalse();
        firedAfterResume.Should().BeTrue();
    }

    [Fact]
    public async Task PausableClock_StoppedLimit_NeverFires()
    {
        using CancellationTokenSource limit = new(Window, new PausableClock(_pause));

        limit.CancelAfter(Timeout.InfiniteTimeSpan);
        await Task.Delay(Window * 2);

        limit.IsCancellationRequested.Should().BeFalse();
    }

    [Fact]
    public async Task Probe_InAJob_WaitsForResume()
    {
        _pause.Pause();

        Task<FfProbeData> probe = InBackgroundJob(
            _pause,
            () => new FfProbeService().CreateAsync(MissingFile)
        );
        bool endedWhilePaused = await EndsWithin(probe, TimeSpan.FromSeconds(5));
        _pause.Resume();
        await probe.WaitAsync(TestDeadlines.SafetyNet);

        endedWhilePaused.Should().BeFalse("a probe in a job must not start while paused");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Scan_InAJob_StopsBetweenItems_UntilResume(bool listFiles)
    {
        MediaScan scan = new(new LocalStorageDriver())
        {
            ProbeRun = (_, _) => Task.FromResult(new FfProbeData()),
        };
        scan.FilterByMediaType("movie");
        if (listFiles)
            scan.EnableFileListing();
        _pause.Pause();

        Task<ConcurrentBag<MediaFolderExtend>> run = InBackgroundJob(
            _pause,
            () => scan.Process(_root.FullName, 2)
        );
        bool endedWhilePaused = await EndsWithin(run, Window);
        _pause.Resume();
        ConcurrentBag<MediaFolderExtend> found = await run.WaitAsync(TestDeadlines.SafetyNet);

        endedWhilePaused.Should().BeFalse("a scan must not read the disk on while paused");
        found.Should().NotBeEmpty();
    }

    [Fact]
    public async Task Scan_HostStopsWhilePaused_IsCancelled_InsteadOfReturningAPartOfTheFiles()
    {
        using CancellationTokenSource host = new();
        MediaScan scan = new(new LocalStorageDriver())
        {
            ProbeRun = (_, _) => Task.FromResult(new FfProbeData()),
        };
        scan.FilterByMediaType("movie").EnableFileListing();
        _pause.Pause();
        Task<ConcurrentBag<MediaFolderExtend>> run = InBackgroundJob(
            _pause,
            () => scan.Process(_root.FullName, 2),
            host.Token
        );

        await host.CancelAsync();

        Func<Task> act = () => run.WaitAsync(TestDeadlines.SafetyNet);
        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task Scan_OutsideAJob_NeverWaits()
    {
        _pause.Pause();

        ConcurrentBag<MediaFolderExtend> found = await new MediaScan(new LocalStorageDriver())
            .Process(_root.FullName, 2)
            .WaitAsync(TestDeadlines.SafetyNet);

        found.Should().NotBeEmpty();
    }

    [Fact]
    public async Task StartUnmarked_WorkSharedWithPlayback_DoesNotWaitForTheJobsPause()
    {
        _pause.Pause();

        bool waited = await InBackgroundJob(
            _pause,
            async () =>
            {
                Task shared = BackgroundWork.StartUnmarked(() =>
                    BackgroundWork.WaitWhilePausedAsync()
                );
                await shared.WaitAsync(TestDeadlines.SafetyNet);
                return BackgroundWork.Current is null;
            }
        );

        waited.Should().BeFalse("the job itself keeps its mark");
    }

    [Fact]
    public async Task PausableTimeout_InAJob_StandsStillWhilePaused()
    {
        _pause.Pause();

        bool firedWhilePaused = await InBackgroundJob(
            _pause,
            async () =>
            {
                using PausableTimeout timeout = new();
                timeout.CancelAfter(TimeSpan.FromMilliseconds(50));
                Task fired = Task.Delay(Timeout.Infinite, timeout.Token);
                bool early = await EndsWithin(fired, Window);
                _pause.Resume();
                (await EndsWithin(fired, TestDeadlines.SafetyNet)).Should().BeTrue();
                timeout.TimedOut.Should().BeTrue();
                return early;
            }
        );

        firedWhilePaused.Should().BeFalse();
    }

    [Fact]
    public void PausedTimeSince_CountsOnlyPausesAfterThatMoment()
    {
        _pause.Pause();
        SpinWait.SpinUntil(() => _pause.PausedTimeSince(DateTime.MinValue) > TimeSpan.Zero);
        _pause.Resume();

        _pause.PausedTimeSince(DateTime.MinValue).Should().BePositive();
        _pause.PausedTimeSince(DateTime.UtcNow.AddMinutes(1)).Should().Be(TimeSpan.Zero);
    }
}
