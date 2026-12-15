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

using Newtonsoft.Json;
using NoMercy.PluginSdk.Access;
using NoMercy.Realtime;

namespace NoMercy.Service.Realtime;

/// <summary>
/// Sends one account's plugin access answer on the old plugin hub, then to the user's room on /realtime,
/// under the old event name and with the old fields.
/// </summary>
internal sealed class PluginAccessRealtime(IPluginAccessHub old, IRealtimePublisher realtime)
    : IPluginAccessHub
{
    public const string Event = "PluginAccessChanged";

    public sealed record Changed(
        [property: JsonProperty("pluginId")] string PluginId,
        [property: JsonProperty("access")] string Access
    );

    public void Send(Guid userId, Ulid pluginId, string access)
    {
        old.Send(userId, pluginId, access);
        _ = realtime.ToUser(userId, Event, new Changed(pluginId.ToString(), access));
    }
}
