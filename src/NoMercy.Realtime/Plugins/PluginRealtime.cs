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
        Envelope envelope
    )
    {
        if (envelope.Event != PluginEvents.Send)
            return Refused(404, "Unknown plugin event", envelope.Event);

        string pluginRoom = RoomNames.IdOf(envelope.Topic);
        string pluginId = pluginRoom.Split(':')[0];
        string? method = envelope.Payload?.Value<string>(MethodField);

        if (string.IsNullOrWhiteSpace(pluginId) || string.IsNullOrWhiteSpace(method))
            return Refused(400, "A plugin message needs a plugin and a method", null);

        if (!rights.CanJoin(caller, envelope.Topic))
            return Refused(403, "No access to this plugin", pluginId);

        bool delivered = await requests.Send(
            caller,
            connectionId,
            envelope.Topic,
            pluginId,
            method,
            envelope.Payload![PayloadField]
        );

        return delivered switch
        {
            true => RealtimeReply.Accepted(),
            false => Refused(403, "No access to this plugin", pluginId),
        };
    }

    private static RealtimeReply Refused(int status, string title, string? detail) =>
        Refusal.Of(status, title, detail);
}
