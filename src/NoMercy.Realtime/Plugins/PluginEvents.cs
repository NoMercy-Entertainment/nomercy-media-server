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

namespace NoMercy.Realtime.Plugins;

public static class PluginEvents
{
    /// <summary>A caller request: one message for a plugin's handler. The payload holds "method" and "payload".</summary>
    public const string Send = "plugin.send";

    /// <summary>What a plugin pushes to its room, to one user, or answers to the sender: pluginId, type, payload.</summary>
    public const string Message = "PluginMessage";

    /// <summary>What a user may do with a plugin changed: pluginId, access.</summary>
    public const string AccessChanged = "PluginAccessChanged";
}
