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

using NoMercy.Api.WebSockets;
using NoMercy.Networking.Messaging;
using NoMercy.Pages.Dashboard.Admin;

namespace NoMercy.Service.Realtime;

/// <summary>Same answer as the old devices endpoint: a device-bus link or a connected hub client.</summary>
internal sealed class DeviceOnline(DeviceBusRegistry bus, ConnectedClients clients) : IDeviceOnline
{
    public bool IsOnline(Ulid deviceId) =>
        bus.IsOnline(deviceId) || clients.Clients.Values.Any(c => c.Id == deviceId);
}
