// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Queue;
using NoMercy.Database.Queries.Jobs;
using NoMercy.Queue.MediaServer;
using NoMercy.Tests.Queue.TestHelpers;
using NoMercyQueue.Core;
using NoMercyQueue.Core.Models;
using Xunit;

namespace NoMercy.Tests.Queue;

public sealed class QueueJobEditsTests : IDisposable
{
    private const string Payload = "{}";
    private const string Schedule = "0 * * * *";
    private static readonly DateTime Now = new(2025, 2, 1, 0, 0, 0, DateTimeKind.Utc);
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly TestQueueContext _context;
    private readonly EfQueueContextAdapter _adapter;

    public QueueJobEditsTests()
    {
        _connection.Open();
        _context = new(new DbContextOptionsBuilder<QueueContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();
        _adapter = new(_context);
    }

    public void Dispose()
    {
        _adapter.Dispose();
        _context.Dispose();
        _connection.Dispose();
    }

    private QueueJobModel Enqueue(string queue = "sample")
    {
        QueueJobModel job = new()
        {
            Queue = queue,
            Payload = Payload,
            Priority = 3,
            AvailableAt = Now,
            ReservedAt = Now,
            Attempts = 2,
            Interruptions = 1,
        };
        _adapter.AddJob(job);
        return job;
    }

    private static FailedJobModel Failure() =>
        new()
        {
            Queue = "sample",
            Payload = Payload,
            Exception = "Example failure",
            Uuid = Guid.NewGuid(),
        };

    [Fact]
    public void Enqueue_assigns_the_database_id_and_hash()
    {
        QueueJobModel job = Enqueue();
        QueueJob saved = _context.QueueJobs.AsNoTracking().Single();
        saved.Id.Should().BePositive();
        saved.Id.Should().Be(job.Id);
        saved.PayloadHash.Should().Be(QueuePayloadHash.For(Payload));
    }

    [Fact]
    public void Removal_deletes_only_the_requested_job()
    {
        QueueJobModel job = Enqueue();
        QueueJobModel other = Enqueue("other");
        _adapter.RemoveJob(job);
        _context.QueueJobs.AsNoTracking().Single().Id.Should().Be(other.Id);
    }

    [Fact]
    public void Updating_priority_keeps_the_payload()
    {
        QueueJobModel job = Enqueue();
        job.Priority = 42;
        _adapter.UpdateJob(job);
        QueueJob row = _context.QueueJobs.AsNoTracking().Single();
        row.Priority.Should().Be(42);
        row.Payload.Should().Be(Payload);
    }

    [Fact]
    public void Payload_replacement_releases_the_reservation()
    {
        QueueJobModel job = Enqueue();
        const string replacement = "[]";
        _adapter.UpdateJobPayload(job.Id, replacement, Now);
        QueueJob row = _context.QueueJobs.AsNoTracking().Single();
        row.Payload.Should().Be(replacement);
        row.PayloadHash.Should().Be(QueuePayloadHash.For(replacement));
        row.ReservedAt.Should().BeNull();
        row.Attempts.Should().Be(0);
    }

    [Fact]
    public void Clearing_interruptions_preserves_attempts()
    {
        QueueJobModel job = Enqueue();
        _adapter.ClearInterruptions(job.Id);
        QueueJob row = _context.QueueJobs.AsNoTracking().Single();
        row.Interruptions.Should().Be(0);
        row.Attempts.Should().Be(2);
    }

    [Fact]
    public void Reset_releases_and_counts_an_interruption()
    {
        Enqueue();
        _adapter.ResetAllReservedJobs();
        QueueJob row = _context.QueueJobs.AsNoTracking().Single();
        row.Interruptions.Should().Be(2);
        row.Attempts.Should().Be(1);
        row.ReservedAt.Should().BeNull();
    }

    [Fact]
    public void Cleanup_removes_only_legacy_encoder_tasks()
    {
        Enqueue(QueueNames.EncoderTask);
        QueueJobModel current = Enqueue(QueueNames.Encoder);
        QueueJobQueries.DropLegacyEncoderTasks(_context).Should().Be(1);
        _context.QueueJobs.AsNoTracking().Single().Id.Should().Be(current.Id);
    }

    [Fact]
    public void Adding_a_failure_keeps_the_exception()
    {
        FailedJobModel failed = Failure();
        _adapter.AddFailedJob(failed);
        _context.FailedJobs.AsNoTracking().Single().Exception.Should().Be(failed.Exception);
    }

    [Fact]
    public async Task Retention_keeps_the_failure_at_the_cutoff()
    {
        FailedJobModel expired = Failure();
        expired.FailedAt = Now.AddMinutes(-1);
        FailedJobModel current = Failure();
        current.FailedAt = Now;
        _adapter.AddFailedJob(expired);
        _adapter.AddFailedJob(current);

        int deleted = await FailedJobQueries.DeleteBeforeAsync(
            _context,
            Now,
            CancellationToken.None
        );

        deleted.Should().Be(1);
        FailedJob saved = await _context.FailedJobs.AsNoTracking().SingleAsync();
        saved.Uuid.Should().Be(current.Uuid);
    }

    [Fact]
    public void Failed_job_removal_keeps_queued_work()
    {
        FailedJobModel failed = Failure();
        _adapter.AddFailedJob(failed);
        QueueJobModel job = Enqueue();
        failed.Id = _context.FailedJobs.AsNoTracking().Single().Id;
        _adapter.RemoveFailedJob(failed);
        _context.FailedJobs.AsNoTracking().Should().BeEmpty();
        _context.QueueJobs.AsNoTracking().Single().Id.Should().Be(job.Id);
    }

    [Fact]
    public void Failing_a_job_replaces_it_with_its_failure()
    {
        FailedJobModel failed = Failure();
        _adapter.AddFailedJobAndRemoveJob(failed, Enqueue());
        _context.QueueJobs.AsNoTracking().Should().BeEmpty();
        _context.FailedJobs.AsNoTracking().Single().Id.Should().Be(failed.Id);
    }

    private CronJobModel ScheduleJob()
    {
        CronJobModel job = new()
        {
            Name = "Example",
            CronExpression = Schedule,
            JobType = "SampleJob",
        };
        _adapter.AddCronJob(job);
        job.Id = _context.CronJobs.AsNoTracking().Single().Id;
        return job;
    }

    [Fact]
    public void Adding_a_schedule_keeps_its_expression()
    {
        ScheduleJob();
        _context.CronJobs.AsNoTracking().Single().CronExpression.Should().Be(Schedule);
    }

    [Fact]
    public void Updating_a_schedule_disables_it()
    {
        CronJobModel job = ScheduleJob();
        job.IsEnabled = false;
        _adapter.UpdateCronJob(job);
        _context.CronJobs.AsNoTracking().Single().IsEnabled.Should().BeFalse();
    }

    [Fact]
    public void Removing_a_schedule_deletes_the_row()
    {
        _adapter.RemoveCronJob(ScheduleJob());
        _context.CronJobs.AsNoTracking().Should().BeEmpty();
    }
}
