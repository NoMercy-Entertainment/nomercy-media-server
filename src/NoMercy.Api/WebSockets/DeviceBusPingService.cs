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

using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace NoMercy.Api.WebSockets;

/// <summary>Pings every device on the bus and evicts the ones that went silent.</summary>
public sealed class DeviceBusPingService(
    DeviceBusRegistry registry,
    ILogger<DeviceBusPingService> logger
) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using PeriodicTimer timer = new(DeviceBusRegistry.PingInterval);
        while (await WaitForTickAsync(timer, stoppingToken))
        {
            try
            {
                int evicted = await registry.PingAndEvictAsync(DateTime.UtcNow, stoppingToken);
                if (evicted > 0)
                    logger.LogInformation("device-bus evicted {Count} silent socket(s)", evicted);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "device-bus ping round failed");
            }
        }
    }

    private static async Task<bool> WaitForTickAsync(PeriodicTimer timer, CancellationToken ct)
    {
        try
        {
            return await timer.WaitForNextTickAsync(ct);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
