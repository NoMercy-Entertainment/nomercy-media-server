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
using NoMercy.Realtime.Features;
using NoMercy.Realtime.Rooms;
using NoMercy.Rune;
using NoMercy.Rune.Realtime;

namespace NoMercy.Realtime.Plugins;

public sealed class PluginRealtime(IPluginRequests requests, RoomRights rights) : IRealtimeFeature
{
    private const string MethodField = "method";
    private const string PayloadField = "payload";

    public string Kind => RoomNames.PluginKind;

    public async Task<RealtimeReply> Handle(
        RealtimeCaller caller,
        string connectionId,
        Envelope envelope,
        CancellationToken ct = default
    )
    {
        if (envelope.Event != PluginEvents.Send)
            return Refusal.Of(404, "Unknown plugin event", envelope.Event);

        string pluginId = RoomNames.IdOf(envelope.Topic).Split(':')[0];

        if (
            envelope.Payload is not JObject body
            || string.IsNullOrWhiteSpace(pluginId)
            || MethodOf(body) is not { } method
        )
            return Refusal.Of(400, "A plugin message needs a plugin and a method", null);

        if (!rights.CanJoin(caller, envelope.Topic))
            return NoAccess(pluginId);

        bool delivered = await requests.Send(
            caller,
            connectionId,
            envelope.Topic,
            pluginId,
            method,
            body[PayloadField],
            ct
        );

        return delivered switch
        {
            true => RealtimeReply.Accepted(),
            false => NoAccess(pluginId),
        };
    }

    private static RealtimeReply NoAccess(string pluginId) =>
        Refusal.Of(403, "No access to this plugin", pluginId);

    private static string? MethodOf(JObject body) =>
        body[MethodField] switch
        {
            JValue { Value: string text } when !string.IsNullOrWhiteSpace(text) => text,
            _ => null,
        };
}
