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

namespace NoMercy.Realtime.Devices;

/// <summary>Reports every known device to the account once at start, without holding the start up.</summary>
internal sealed class DeviceUplinkStart(DeviceUplink uplink) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _ = uplink.SendKnown();
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
