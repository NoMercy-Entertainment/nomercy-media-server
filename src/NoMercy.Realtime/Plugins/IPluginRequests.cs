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

using Newtonsoft.Json.Linq;
using NoMercy.Realtime.Callers;

namespace NoMercy.Realtime.Plugins;

/// <summary>The host's plugin router, seen from /realtime. The old plugin hub calls the same service.</summary>
public interface IPluginRequests
{
    /// <summary>Hands one message to the plugin; false when the caller has no access to it.</summary>
    Task<bool> Send(
        RealtimeCaller caller,
        string connectionId,
        string topic,
        string pluginId,
        string method,
        JToken? payload,
        CancellationToken ct = default
    );
}

internal sealed class NoPluginRequests : IPluginRequests
{
    public Task<bool> Send(
        RealtimeCaller caller,
        string connectionId,
        string topic,
        string pluginId,
        string method,
        JToken? payload,
        CancellationToken ct = default
    ) => Task.FromResult(false);
}
