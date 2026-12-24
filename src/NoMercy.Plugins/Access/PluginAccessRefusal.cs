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

namespace NoMercy.PluginSdk.Access;

/// <summary>
/// One wording, so a plugin's page and a plugin's own REST route refuse the
/// same caller the same way.
/// </summary>
public static class PluginAccessRefusal
{
    public static PluginRefusal For(Ulid pluginId) =>
        new(
            PluginRefusalCodes.AccessDenied,
            pluginId.ToString(),
            "That did not open.",
            "This plugin is not shared with your account on this server.",
            "Ask the owner of this server to share it, or buy it on nomercy.tv with your own account.",
            PluginRefusalSeverity.Blocked
        );

    /// <summary>For a caller who does have the plugin, on a part of it that is the owner's.</summary>
    public static PluginRefusal OwnerOnly(Ulid pluginId) =>
        For(pluginId) with
        {
            Why = "This part of the plugin is for the owner of this server.",
            Fix = "Ask the owner to open it, or to change it for you.",
        };
}
