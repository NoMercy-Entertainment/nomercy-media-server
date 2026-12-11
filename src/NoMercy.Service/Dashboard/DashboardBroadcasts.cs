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

namespace NoMercy.Service.Dashboard;

/// <summary>The two dashboard streams, each behind one switch that the old hub and /realtime share.</summary>
internal sealed class DashboardBroadcasts(
    ResourceMonitorService resources,
    LogBroadcastService logs
)
{
    public HeldBroadcast Resources { get; } =
        new(resources.Start, resources.Stop, () => resources.ActiveSubscribers);

    public HeldBroadcast Logs { get; } = new(logs.Start, logs.Stop, () => logs.ActiveSubscribers);
}
