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

using NoMercy.PluginSdk.Abstractions;
using NoMercy.Realtime;
using NoMercy.Realtime.Plugins;

namespace NoMercy.Service.Realtime;

/// <summary>Answers a plugin's reply to the one connection that sent the message.</summary>
internal sealed class RealtimePluginClient(
    IRealtimePublisher publisher,
    string connectionId,
    string topic,
    Ulid pluginId
) : IPluginHubClient
{
    public Task SendAsync(string type, object? payload) =>
        publisher.ToConnection(
            connectionId,
            topic,
            PluginEvents.Message,
            PluginMessages.Of(pluginId, type, payload)
        );
}
