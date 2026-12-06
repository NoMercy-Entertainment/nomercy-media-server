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
using NoMercy.Providers.Helpers;
using NoMercy.Setup.Boot;
using NoMercy.Setup.Server;

namespace NoMercy.Service.Hosting;

public static class HostLifecycleHooks
{
    /// <param name="secure">False for the setup host, which serves only until the HTTPS host replaces it.</param>
    public static void Register(WebApplication app, Stopwatch stopWatch, bool secure = true)
    {
        app.Services.GetService<IHostApplicationLifetime>()
            ?.ApplicationStarted.Register(() =>
            {
                app.Services.GetRequiredService<IBootStatus>().MarkStarted();
                stopWatch.Stop();
                ReportReady(app.Services.GetService<SetupState>(), secure);
            });

        app.Services.GetService<IHostApplicationLifetime>()
            ?.ApplicationStopping.Register(() =>
            {
                Logger.App("Application is shutting down...");
                if (secure)
                    ProviderQueues.ShutdownAll();
            });
    }

    // The setup host is not ready: Ready waits for the secure host (or ServerRunner's HTTP-only fallback).
    private static void ReportReady(SetupState? setup, bool secure)
    {
        BootProgress boot = BootProgress.Shared;
        boot.Complete(BootStep.StartingWebServer);
        if (!secure)
            return;

        boot.Complete(BootStep.StartingSecureWebServer);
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
