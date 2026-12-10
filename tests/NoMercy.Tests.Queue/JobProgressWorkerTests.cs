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
using NoMercy.Database;
using NoMercy.Database.Models.Queue;
using NoMercy.Tests.Queue.TestHelpers;
using NoMercyQueue;
using NoMercyQueue.Core.Interfaces;
using NoMercyQueue.Core.Progress;
using NoMercyQueue.Workers;
using Xunit;

namespace NoMercy.Tests.Queue;

[Trait("Category", "Unit")]
public sealed class JobProgressWorkerTests : IDisposable
{
    private sealed class RecordingProgress : IJobProgressPublisher
    {
        public ConcurrentQueue<JobProgress> Sent { get; } = new();

        public void Publish(JobProgress progress) => Sent.Enqueue(progress);
    }

    public sealed class HalfwayReportingJob : IShouldQueue, IReportsProgress
    {
        private IJobProgress? _progress;

        public string QueueName => "library";
        public int Priority => 1;

        public void UseProgress(IJobProgress progress) => _progress = progress;

        public Task Handle()
        {
            _progress?.Report(50, "Halfway");
            return Task.CompletedTask;
        }
    }

    public sealed class FailingJob : IShouldQueue
    {
        public string QueueName => "library";
        public int Priority => 1;

        public Task Handle() => throw new InvalidOperationException("broken on purpose");
    }

    public sealed class GivingUpJob : IShouldQueue
    {
        public string QueueName => "library";
        public int Priority => 1;

        public Task Handle() =>
            throw new NoMercyQueue.Core.JobFailedException("the drive is in use");
    }

    private readonly QueueContext _context;
    private readonly IQueueContext _adapter;
    private readonly JobQueue _jobQueue;
    private readonly RecordingProgress _progress = new();

    public JobProgressWorkerTests()
    {
        (_context, _adapter) = TestQueueContextFactory.CreateInMemoryContextWithAdapter();
        _jobQueue = new(_adapter, maxAttempts: 1);
    }

    public void Dispose()
    {
        _adapter.Dispose();
        _context.Dispose();
    }

    private async Task<int> RunOne(IShouldQueue job, JobQueue? jobQueue = null)
    {
        QueueJob queueJob = new()
        {
            Queue = "library",
            Payload = SerializationHelper.Serialize(job),
            AvailableAt = DateTime.UtcNow,
        };
        _context.QueueJobs.Add(queueJob);
        await _context.SaveChangesAsync();

        QueueWorker worker = new(jobQueue ?? _jobQueue, name: "library", progress: _progress);
        TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        worker.WorkCompleted += (_, _) => done.TrySetResult();
        using CancellationTokenSource stop = new(TimeSpan.FromSeconds(30));

        Task running = Task.Run(async () =>
        {
            try
            {
                await worker.StartAsync(stop.Token);
            }
            catch (OperationCanceledException) { }
        });
        await done.Task.WaitAsync(TimeSpan.FromSeconds(30));
        await stop.CancelAsync();
        await running;

        return queueJob.Id;
    }

    [Fact]
    public async Task A_job_that_reports_progress_sends_running_its_own_percent_and_completed_for_its_queue_id()
    {
        int id = await RunOne(new HalfwayReportingJob());

        _progress
            .Sent.Select(progress =>
                (progress.JobId, progress.Kind, progress.State, progress.Percent, progress.Message)
            )
            .Should()
            .Equal(
                (id, "halfway-reporting", JobState.Running, (double?)null, (string?)null),
                (id, "halfway-reporting", JobState.Running, 50, "Halfway"),
                (id, "halfway-reporting", JobState.Completed, 100, null)
            );
    }

    [Fact]
    public async Task A_job_that_fails_ends_with_a_failed_report()
    {
        int id = await RunOne(new FailingJob());

        JobProgress last = _progress.Sent.Last();
        last.JobId.Should().Be(id);
        last.Kind.Should().Be("failing");
        last.State.Should().Be(JobState.Failed);
    }

    [Fact]
    public async Task A_failed_attempt_that_will_be_retried_sends_no_failed_report()
    {
        await RunOne(new FailingJob(), new JobQueue(_adapter, maxAttempts: 3));

        _progress.Sent.Select(progress => progress.State).Should().Equal(JobState.Running);
    }

    [Fact]
    public async Task A_job_that_says_it_failed_for_good_ends_with_a_failed_report_and_no_retry()
    {
        int id = await RunOne(new GivingUpJob(), new JobQueue(_adapter, maxAttempts: 3));

        JobProgress last = _progress.Sent.Last();
        last.JobId.Should().Be(id);
        last.State.Should().Be(JobState.Failed);
        last.Message.Should().Be("the drive is in use");
        _context.QueueJobs.Should().BeEmpty("a job that failed for good is not queued again");
    }

    [Theory]
    [InlineData("VideoEncodeJob", "video-encode")]
    [InlineData("LibraryScanJob", "library-scan")]
    [InlineData("CoverArtImageJob", "cover-art-image")]
    [InlineData("DiscRip", "disc-rip")]
    public void The_kind_of_a_job_is_its_type_name_in_words(string typeName, string kind)
    {
        JobKind.Of(typeName).Should().Be(kind);
    }

    [Fact]
    public void A_report_outside_zero_to_hundred_is_clamped()
    {
        JobProgressReporter reporter = new(_progress, 3, "library-scan");

        reporter.Report(140);
        reporter.Report(-5);

        _progress.Sent.Select(progress => progress.Percent).Should().Equal(100, 0);
    }
}
