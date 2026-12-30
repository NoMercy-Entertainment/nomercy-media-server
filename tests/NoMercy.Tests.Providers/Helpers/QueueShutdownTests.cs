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

using ProviderQueue = NoMercy.Providers.Helpers.Queue;

namespace NoMercy.Tests.Providers.Helpers;

public class QueueShutdownTests
{
    [Fact]
    public async Task Shutdown_WorkWaitingForASlot_FailsWithoutRunning()
    {
        ProviderQueue queue = new(new() { Concurrent = 1, Interval = 1 });
        TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource release = new();
        Task<int> running = queue.Enqueue(
            async () =>
            {
                started.SetResult();
                await release.Task;
                return 1;
            },
            "running"
        );
        await started.Task.WaitAsync(TestDeadlines.SafetyNet);
        bool waitingRan = false;
        Task<int> waiting = queue.Enqueue(
            () =>
            {
                waitingRan = true;
                return Task.FromResult(2);
            },
            "waiting"
        );

        queue.Shutdown();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            waiting.WaitAsync(TestDeadlines.SafetyNet)
        );
        waitingRan.Should().BeFalse();
        release.SetResult();
        (await running.WaitAsync(TestDeadlines.SafetyNet)).Should().Be(1);
    }

    [Fact]
    public async Task Shutdown_WorkWaitingForTheRateLimit_FailsPromptly()
    {
        ProviderQueue queue = new(new() { Concurrent = 2, Interval = 60_000 });
        await queue.Enqueue(() => Task.FromResult(1), "first");
        bool secondRan = false;
        Task<int> second = queue.Enqueue(
            () =>
            {
                secondRan = true;
                return Task.FromResult(2);
            },
            "second"
        );

        queue.Shutdown();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            second.WaitAsync(TestDeadlines.SafetyNet)
        );
        secondRan.Should().BeFalse();
    }

    [Fact]
    public async Task Enqueue_AfterShutdown_IsRefused()
    {
        ProviderQueue queue = new(new() { Concurrent = 1, Interval = 1 });
        queue.Shutdown();
        bool ran = false;

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            queue.Enqueue(
                () =>
                {
                    ran = true;
                    return Task.FromResult(1);
                },
                "late"
            )
        );

        ran.Should().BeFalse();
    }
}
