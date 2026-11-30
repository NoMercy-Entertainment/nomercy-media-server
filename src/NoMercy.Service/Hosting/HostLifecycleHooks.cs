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
using NoMercy.NmSystem.Status;
using NoMercy.NmSystem.SystemCalls;
using NoMercy.Setup.Boot;
using NoMercy.Setup.Server;

namespace NoMercy.Service.Hosting;

public static class HostLifecycleHooks
{
    public static void Register(WebApplication app, Stopwatch stopWatch)
    {
        app.Services.GetService<IHostApplicationLifetime>()
            ?.ApplicationStarted.Register(() =>
            {
                app.Services.GetRequiredService<IBootStatus>().MarkStarted();
                stopWatch.Stop();
                ReportReady(app.Services.GetService<SetupState>());
            });

        app.Services.GetService<IHostApplicationLifetime>()
            ?.ApplicationStopping.Register(() =>
            {
                Logger.App("Application is shutting down...");
            });
    }

    // A server still in setup is listening but not ready: Ready waits for setup to finish.
    private static void ReportReady(SetupState? setup)
    {
        BootProgress boot = BootProgress.Shared;
        boot.Complete(BootStep.StartingWebServer);
        if (setup is null || !setup.IsSetupRequired)
        {
            boot.Complete(BootStep.Ready);
            return;
        }

        _ = setup
            .WaitForSetupCompleteAsync()
            .ContinueWith(
                _ => boot.Complete(BootStep.Ready),
                TaskContinuationOptions.OnlyOnRanToCompletion
            );
    }
}
