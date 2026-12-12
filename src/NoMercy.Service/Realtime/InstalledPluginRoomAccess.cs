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
using NoMercy.PluginSdk.Access;
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Rooms;

namespace NoMercy.Service.Realtime;

/// <summary>An installed plugin's rooms follow the same access answer as the old plugin hub's Subscribe.</summary>
internal sealed class InstalledPluginRoomAccess(IPluginAccessResolver access) : IRoomAccess
{
    public string Kind => RoomNames.PluginKind;

    /// <summary>The id is "{pluginId}:{room}".</summary>
    public bool CanJoin(RealtimeCaller caller, string id) =>
        caller is { IsGuest: false, UserId: { } userId }
        && Ulid.TryParse(id.Split(':')[0], out Ulid pluginId)
        && pluginId != Ulid.Empty
        && access.Resolve(pluginId, userId) != PluginAccess.None;
}
