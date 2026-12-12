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

namespace NoMercy.Service.Realtime;

/// <summary>A plugin's push on /realtime: the same message as on the old plugin hub, with the same fields.</summary>
internal static class PluginMessages
{
    public static object Of(Ulid pluginId, string type, object? payload) =>
        new
        {
            pluginId,
            type,
            payload,
        };
}
