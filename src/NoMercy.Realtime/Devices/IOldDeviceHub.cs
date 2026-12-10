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

namespace NoMercy.Realtime.Devices;

/// <summary>The old device hub, for clients that never sent device.hello. The service side implements it.</summary>
public interface IOldDeviceHub
{
    Task Send(string deviceId, string @event, object payload);
}

internal sealed class NoOldDeviceHub : IOldDeviceHub
{
    public Task Send(string deviceId, string @event, object payload) => Task.CompletedTask;
}
