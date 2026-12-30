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
using NoMercy.Setup.Boot;

namespace NoMercy.Tests.Setup.Boot;

[Trait("Category", "Unit")]
public sealed class NetworkStageNotHeldByDownloadsTests
{
    [Fact]
    public async Task RunAll_BinariesDownloadStillRunning_ReportsNetworkingCompletedBeforeItEnds()
    {
        TaskCompletionSource releaseDownloads = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        TaskCompletionSource networkingCompleted = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        ConcurrentBag<string> completedWhileDownloading = [];

        List<StartupTask> tasks =
        [
            .. Start
                .BuildStartupTasks()
                .Where(t => t.Phase > 1)
                .Select(t =>
                    t.Name switch
                    {
                        "Binaries" => t with { Action = () => releaseDownloads.Task },
                        _ => t with { Action = () => Task.CompletedTask },
                    }
                ),
        ];

        StartupTaskRunner runner = new(tasks, ["CreateAppFolders", "UserSettings"])
        {
            TaskCompleted = name =>
            {
                if (!releaseDownloads.Task.IsCompleted)
                {
                    completedWhileDownloading.Add(name);
                    if (name == "Networking")
                        networkingCompleted.TrySetResult();
                }
            },
        };

        Task run = runner.RunAll();
        try
        {
            await networkingCompleted.Task.WaitAsync(TestDeadlines.SafetyNet);
        }
        finally
        {
            releaseDownloads.TrySetResult();
            await run.WaitAsync(TestDeadlines.SafetyNet);
        }

        completedWhileDownloading.Should().Contain("Networking");
    }
}
