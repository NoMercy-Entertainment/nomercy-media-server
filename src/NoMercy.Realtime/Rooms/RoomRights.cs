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

using Microsoft.Extensions.Logging;
using NoMercy.Authorization;
using NoMercy.Realtime.Callers;

namespace NoMercy.Realtime.Rooms;

/// <summary>Who may join which room. Asked on every join and every resync; an unknown kind is refused.</summary>
public sealed class RoomRights(
    IEnumerable<IPluginRoomAccess> plugins,
    IEnumerable<IRoomAccess>? kinds = null,
    ILogger<RoomRights>? logger = null
)
{
    private readonly Dictionary<string, IPluginRoomAccess> _plugins = plugins.ToDictionary(plugin =>
        plugin.PluginId
    );

    private readonly Dictionary<string, IRoomAccess> _kinds = (kinds ?? []).ToDictionary(access =>
        access.Kind
    );

    public bool CanJoin(RealtimeCaller caller, string room)
    {
        string kind = RoomNames.KindOf(room);

        if (kind == RoomNames.PluginKind)
            return PluginAllows(caller, RoomNames.IdOf(room));

        // A kind with its own rule decides for guests too (a guest group's playback rooms).
        if (_kinds.TryGetValue(kind, out IRoomAccess? access))
            return access.CanJoin(caller, RoomNames.IdOf(room));

        // A guest reaches only the rooms of its own group.
        if (caller.IsGuest)
            return false;

        return kind switch
        {
            RoomNames.UserKind => room == RoomNames.User(caller.UserId!.Value),
            RoomNames.DeviceKind => caller.DeviceId is not null
                && room == RoomNames.Device(caller.DeviceId),
            _ => RoomKeys.Of(kind) is { } key
                && RightsLog.Write(logger, caller.Holds(key), key, caller.UserId),
        };
    }

    private bool PluginAllows(RealtimeCaller caller, string pluginRoom)
    {
        int colon = pluginRoom.IndexOf(':');

        if (colon < 0)
            return false;

        // A plugin's own hook decides first; any other plugin falls to the host's rule for installed plugins.
        if (_plugins.TryGetValue(pluginRoom[..colon], out IPluginRoomAccess? plugin))
            return plugin.CanJoin(caller, pluginRoom[(colon + 1)..]);

        return _kinds.TryGetValue(RoomNames.PluginKind, out IRoomAccess? installed)
            && installed.CanJoin(caller, pluginRoom);
    }
}
