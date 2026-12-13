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

namespace NoMercy.Realtime.Dashboard;

public static class DashboardEvents
{
    /// <summary>A caller request on the load room: this connection reads the load; the first reader starts the monitor.</summary>
    public const string ResourcesStart = "resources.start";

    /// <summary>A caller request on the load room: this connection stops reading; the last reader stops the monitor.</summary>
    public const string ResourcesStop = "resources.stop";
}
