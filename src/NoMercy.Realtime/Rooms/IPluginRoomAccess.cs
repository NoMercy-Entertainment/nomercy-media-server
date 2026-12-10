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

/// <summary>
/// A plugin's one access hook for the rooms it owns. Every join of "plugin:{PluginId}:{room}" asks it;
/// a plugin without a hook has no room anyone can join.
/// </summary>
public interface IPluginRoomAccess
{
    string PluginId { get; }

    bool CanJoin(RealtimeCaller caller, string room);
}
