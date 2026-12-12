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

using System.Text.Json.Nodes;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.Api.Plugins;
using NoMercy.Realtime;
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Plugins;

namespace NoMercy.Service.Realtime;

/// <summary>A caller request for a plugin, over /realtime. It runs the service the old plugin hub runs.</summary>
internal sealed class RealtimePluginRequests(PluginRequests requests, IRealtimePublisher publisher)
    : IPluginRequests
{
    public Task<bool> Send(
        RealtimeCaller caller,
        string connectionId,
        string topic,
        string pluginId,
        string method,
        JToken? payload,
        CancellationToken ct = default
    )
    {
        if (!Ulid.TryParse(pluginId, out Ulid id) || id == Ulid.Empty)
            return Task.FromResult(false);

        PluginRequest request = new(
            id,
            method,
            JsonNode.Parse(JsonConvert.SerializeObject(payload)),
            connectionId,
            caller.User,
            caller.AcceptLanguage
        );

        return requests.Send(
            request,
            new RealtimePluginClient(publisher, connectionId, topic, id),
            ct
        );
    }
}
