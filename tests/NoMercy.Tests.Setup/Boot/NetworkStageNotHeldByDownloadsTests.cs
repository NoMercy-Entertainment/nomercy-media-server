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
        List<string> completedWhileDownloading = [];
        bool downloadsReleased = false;

        List<StartupTask> tasks =
        [
            .. Start
                .BuildStartupTasks()
                .Where(t => t.Phase > 1)
                .Select(t =>
                    t.Name switch
                    {
                        "Binaries" => t with
                        {
                            Action = async () =>
                            {
                                await releaseDownloads.Task;
                                downloadsReleased = true;
                            },
                        },
                        _ => t with { Action = () => Task.CompletedTask },
                    }
                ),
        ];

        StartupTaskRunner runner = new(tasks, ["CreateAppFolders", "UserSettings"])
        {
            TaskCompleted = name =>
            {
                if (!downloadsReleased)
                    completedWhileDownloading.Add(name);
            },
        };

        Task run = runner.RunAll();
        await Task.WhenAny(run, Task.Delay(TimeSpan.FromMilliseconds(500)));
        releaseDownloads.TrySetResult();
        await run;

        completedWhileDownloading.Should().Contain("Networking");
    }
}
