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
using NoMercy.Database;
using NoMercy.Database.Models.Queue;
using NoMercy.Tests.Queue.TestHelpers;
using NoMercyQueue;
using NoMercyQueue.Core.Interfaces;
using NoMercyQueue.Core.Models;
using Xunit;

namespace NoMercy.Tests.Queue;

[Trait("Category", "Unit")]
public class ProgressClearsInterruptionsTests : IDisposable
{
    private const byte MaxAttempts = 3;
    private const byte MaxInterruptions = 10;

    private readonly QueueContext _context;
    private readonly IQueueContext _adapter;

    public ProgressClearsInterruptionsTests()
    {
        (_context, _adapter) = TestQueueContextFactory.CreateInMemoryContextWithAdapter();
    }

    public void Dispose()
    {
        _adapter.Dispose();
        _context.Dispose();
    }

    private int Enqueue(string payload)
    {
        QueueJob row = new()
        {
            Queue = "encoder",
            Payload = payload,
            Priority = 4,
            AvailableAt = new(2026, 7, 27, 23, 10, 21, DateTimeKind.Utc),
            CreatedAt = new(2026, 7, 27, 23, 10, 21, DateTimeKind.Utc),
        };
        _context.QueueJobs.Add(row);
        _context.SaveChanges();
        return row.Id;
    }

    private JobQueue Queue() => new(_adapter, MaxAttempts, null, MaxInterruptions);

    [Fact]
    public void ClearInterruptions_AfterAHardStop_ResetsTheCountOfThatJobOnly()
    {
        int resumed = Enqueue("resumed");
        int other = Enqueue("other");
        JobQueue queue = Queue();
        queue.ReserveJob("encoder", null);
        queue.ReserveJob("encoder", null);
        queue.ResetAllReservedJobs();

        queue.ClearInterruptions(resumed);

        _context.QueueJobs.Single(job => job.Id == resumed).Interruptions.Should().Be(0);
        _context.QueueJobs.Single(job => job.Id == other).Interruptions.Should().Be(1);
    }

    [Fact]
    public void FailStrandedJobs_TenHardStopsEachFollowedByProgress_KeepsTheJob()
    {
        int id = Enqueue("long encode");
        JobQueue queue = Queue();

        for (int stop = 0; stop < MaxInterruptions + 2; stop++)
        {
            queue.ReserveJob("encoder", null).Should().NotBeNull();
            queue.ResetAllReservedJobs();
            queue.FailStrandedJobs().Should().Be(0);
            queue.ReserveJob("encoder", null).Should().NotBeNull();
            queue.ClearInterruptions(id);
            queue.ResetAllReservedJobs();
        }

        _context.QueueJobs.Should().ContainSingle(job => job.Id == id);
        _context.FailedJobs.Should().BeEmpty();
    }

    [Fact]
    public void FailStrandedJobs_TenHardStopsWithoutProgress_StillRetiresTheJob()
    {
        Enqueue("crash loop");
        JobQueue queue = Queue();

        for (int stop = 0; stop < MaxInterruptions; stop++)
        {
            queue.ReserveJob("encoder", null);
            queue.ResetAllReservedJobs();
        }

        queue.FailStrandedJobs().Should().Be(1);
        _context.FailedJobs.Should().ContainSingle(job => job.Payload == "crash loop");
    }
}
