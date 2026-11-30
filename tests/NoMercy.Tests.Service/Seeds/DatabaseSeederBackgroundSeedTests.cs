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

using NoMercy.Service.Seeds;

namespace NoMercy.Tests.Service.Seeds;

[Trait("Category", "Unit")]
public sealed class DatabaseSeederBackgroundSeedTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task RunSeeds_BackgroundSeedNeverAnswers_ReturnsWithoutWaitingForIt()
    {
        TaskCompletionSource neverAnswers = new(TaskCreationOptions.RunContinuationsAsynchronously);
        bool backgroundStarted = false;
        bool awaitedRan = false;

        Task run = DatabaseSeeder.RunSeeds(
            [
                () =>
                {
                    awaitedRan = true;
                    return Task.CompletedTask;
                },
            ],
            [
                () =>
                {
                    backgroundStarted = true;
                    return neverAnswers.Task;
                },
            ]
        );

        Task finished = await Task.WhenAny(run, Task.Delay(Patience));

        finished.Should().BeSameAs(run);
        awaitedRan.Should().BeTrue();
        SpinWait.SpinUntil(() => backgroundStarted, Patience).Should().BeTrue();
        neverAnswers.SetResult();
    }

    [Fact]
    public async Task RunSeeds_AwaitedSeedFails_StillRunsTheNextAwaitedSeed()
    {
        bool secondRan = false;

        await DatabaseSeeder.RunSeeds(
            [
                () => throw new InvalidOperationException("offline"),
                () =>
                {
                    secondRan = true;
                    return Task.CompletedTask;
                },
            ],
            []
        );

        secondRan.Should().BeTrue();
    }

    [Fact]
    public async Task RunSeeds_BackgroundSeedFails_DoesNotFaultTheRun()
    {
        TaskCompletionSource ran = new(TaskCreationOptions.RunContinuationsAsynchronously);

        await DatabaseSeeder.RunSeeds(
            [],
            [
                () =>
                {
                    ran.SetResult();
                    throw new InvalidOperationException("offline");
                },
            ]
        );

        Task finished = await Task.WhenAny(ran.Task, Task.Delay(Patience));
        finished.Should().BeSameAs(ran.Task);
    }
}
