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

using NoMercy.Api.Plugins;
using NoMercy.NmSystem.SystemCalls;
using NoMercy.PluginSdk.Abstractions;

namespace NoMercy.Service.Workers;

// Runs the server update check and the plugin catalog refresh on a fixed cadence,
// then tells the owner about anything newer, so IUpdateStatus stays fresh and
// an update is never silent.
public sealed class PeriodicUpdateCheckService(
    IUpdateChecker updateChecker,
    IPluginRepository pluginRepository,
    IUpdateAnnouncer updateAnnouncer,
    ILogger<PeriodicUpdateCheckService> logger
) : BackgroundService
{
    private static readonly TimeSpan InitialDelay = TimeSpan.FromSeconds(10);

    public static readonly TimeSpan CheckInterval = TimeSpan.FromHours(6);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            // Let the host settle before the first network call.
            await Task.Delay(InitialDelay, stoppingToken);

            while (!stoppingToken.IsCancellationRequested)
            {
                await RunOnceAsync(stoppingToken);

                await Task.Delay(CheckInterval, stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
            // Host is shutting down — exit cleanly.
        }
    }

    // Each step stands alone: one failing check stops neither the others nor the loop.
    internal async Task RunOnceAsync(CancellationToken ct)
    {
        await RunStepAsync("plugin catalog refresh", () => pluginRepository.RefreshAsync(ct), ct);
        await RunStepAsync("server update check", () => updateChecker.IsUpdateAvailableAsync(), ct);
        await RunStepAsync("update announcement", () => updateAnnouncer.AnnounceAsync(ct), ct);
    }

    private async Task RunStepAsync(string name, Func<Task> step, CancellationToken ct)
    {
        try
        {
            await step();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "The periodic {Step} failed; it runs again next time.",
                name
            );
        }
    }
}
