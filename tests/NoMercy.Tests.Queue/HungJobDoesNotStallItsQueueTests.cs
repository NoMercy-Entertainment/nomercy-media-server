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
using Microsoft.Extensions.Logging.Abstractions;
using NoMercy.Tests.Queue.TestHelpers;
using NoMercyQueue;
using NoMercyQueue.Core.Models;
using Xunit;

namespace NoMercy.Tests.Queue;

/// <summary>A job that never returns must not stop its queue for good (#722).</summary>
[Trait("Category", "Unit")]
public sealed class HungJobDoesNotStallItsQueueTests : IDisposable
{
    private const string QueueName = "hanging";
    private static readonly TimeSpan NextJobWindow = TimeSpan.FromSeconds(8);

    private readonly string _hungGate = Guid.NewGuid().ToString();
    private readonly string _freeGate = Guid.NewGuid().ToString();
    private readonly TestQueueContextAdapter _context = new();

    public HungJobDoesNotStallItsQueueTests()
    {
        HangingProbeJob.Gates[_hungGate] = new(false);
        HangingProbeJob.Gates[_freeGate] = new(true);
    }

    public void Dispose()
    {
        HangingProbeJob.Gates[_hungGate].Set();
    }

    private QueueRunner BuildRunner(int workers, Dictionary<string, TimeSpan>? timeouts = null) =>
        new(
            _context,
            new QueueConfiguration
            {
                WorkerCounts = new() { [QueueName] = workers },
                JobTimeouts = timeouts ?? [],
            },
            NullLoggerFactory.Instance
        );

    private HangingProbeJob Enqueue(QueueRunner runner, string gate)
    {
        HangingProbeJob job = new() { GateKey = gate };
        runner.Queue.Enqueue(
            new QueueJobModel
            {
                Queue = QueueName,
                Payload = SerializationHelper.Serialize(job),
                AvailableAt = DateTime.UtcNow,
            }
        );
        return job;
    }

    private static async Task<bool> RanWithinAsync(HangingProbeJob job, TimeSpan window)
    {
        DateTime deadline = DateTime.UtcNow + window;
        while (DateTime.UtcNow < deadline)
        {
            if (HangingProbeJob.Runs.Contains(job.InstanceId))
                return true;
            await Task.Delay(20);
        }
        return false;
    }

    [Fact]
    public async Task Worker_JobRunsPastItsTimeout_SameWorkerRunsTheNextJob()
    {
        QueueRunner runner = BuildRunner(
            workers: 1,
            new() { [QueueName] = TimeSpan.FromMilliseconds(300) }
        );
        await runner.Initialize();

        HangingProbeJob hung = Enqueue(runner, _hungGate);
        (await RanWithinAsync(hung, QueueTestTiming.WaitWindow)).Should().BeTrue();
        HangingProbeJob next = Enqueue(runner, _freeGate);

        bool nextRan = await RanWithinAsync(next, NextJobWindow);

        await runner.StopAll();
        nextRan.Should().BeTrue("the hung job passed its timeout, so its worker must move on");
    }

    [Fact]
    public async Task SetWorkerCount_RaisedAfterLoweringWhileEveryWorkerIsBlocked_StartsAWorker()
    {
        QueueRunner runner = BuildRunner(workers: 2);
        await runner.Initialize();

        HangingProbeJob firstHung = Enqueue(runner, _hungGate);
        HangingProbeJob secondHung = Enqueue(runner, _hungGate);
        (await RanWithinAsync(firstHung, QueueTestTiming.WaitWindow)).Should().BeTrue();
        (await RanWithinAsync(secondHung, QueueTestTiming.WaitWindow)).Should().BeTrue();

        await runner.SetWorkerCount(QueueName, 1, null);
        await runner.SetWorkerCount(QueueName, 2, null);
        HangingProbeJob next = Enqueue(runner, _freeGate);

        bool nextRan = await RanWithinAsync(next, NextJobWindow);

        await runner.StopAll();
        nextRan
            .Should()
            .BeTrue("raising the count must start a worker even when the old ones are blocked");
    }
}
