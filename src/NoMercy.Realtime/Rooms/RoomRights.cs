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

using NoMercy.Realtime.Callers;

namespace NoMercy.Realtime.Rooms;

/// <summary>Who may join which room. Asked on every join and every resync; an unknown kind is refused.</summary>
public sealed class RoomRights(IEnumerable<IPluginRoomAccess> plugins)
{
    private readonly Dictionary<string, IPluginRoomAccess> _plugins = plugins.ToDictionary(plugin =>
        plugin.PluginId
    );

    public bool CanJoin(RealtimeCaller caller, string room)
    {
        string kind = RoomNames.KindOf(room);

        if (kind == RoomNames.PluginKind)
            return PluginAllows(caller, RoomNames.IdOf(room));

        // A guest reaches only the rooms of its own party, which are plugin rooms.
        if (caller.IsGuest)
            return false;

        return kind switch
        {
            RoomNames.UserKind => room == RoomNames.User(caller.UserId!.Value),
            RoomNames.DeviceKind => caller.DeviceId is not null
                && room == RoomNames.Device(caller.DeviceId),
            RoomNames.Server
            or RoomNames.PageKind
            or RoomNames.TranscodeKind
            or RoomNames.AnalysisKind
            or RoomNames.MusicSessionKind => true,
            // The old dashboard hub sends to every moderator; its rooms keep that audience.
            RoomNames.Dashboard => caller.IsModerator,
            RoomNames.Ripper or RoomNames.Drives or RoomNames.Activity or RoomNames.JobKind =>
                caller.IsOwner,
            _ => false,
        };
    }

    private bool PluginAllows(RealtimeCaller caller, string pluginRoom)
    {
        int colon = pluginRoom.IndexOf(':');

        if (colon < 0)
            return false;

        return _plugins.TryGetValue(pluginRoom[..colon], out IPluginRoomAccess? plugin)
            && plugin.CanJoin(caller, pluginRoom[(colon + 1)..]);
    }
}
