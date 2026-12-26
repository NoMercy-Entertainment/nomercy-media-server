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

namespace NoMercy.PluginSdk.Abstractions;

/// <summary>
/// The release channels an index may name for a version, and which of them an
/// owner's choice lets through. A name outside this list is never installable.
/// </summary>
public static class PluginChannels
{
    public const string Stable = "stable";
    public const string Beta = "beta";

    /// <summary>The channel an owner follows until they choose another.</summary>
    public const string Default = Stable;

    public static bool IsInstallable(string? channel) => channel is Stable or Beta;

    /// <summary>A stable build suits every owner; a beta build only the owner who chose beta.</summary>
    public static bool Offers(string chosen, string? versionChannel) =>
        versionChannel switch
        {
            Stable => IsInstallable(chosen),
            Beta => chosen == Beta,
            _ => false,
        };

    /// <summary>Installing a beta build by hand is the owner choosing beta; a stable build changes nothing.</summary>
    public static string ChoiceAfterInstall(string current, string installedVersionChannel) =>
        (installedVersionChannel == Beta) switch
        {
            true => Beta,
            false => current,
        };

    /// <summary>Null when the channel is one this server knows.</summary>
    public static PluginRefusal? RefuseUnknown(string? channel, string subject) =>
        IsInstallable(channel) switch
        {
            true => null,
            false => new(
                PluginRefusalCodes.ChannelUnknown,
                subject,
                "The server did not use the release channel.",
                $"The server knows the channels {Stable} and {Beta}, and '{channel}' is neither.",
                $"Pick the {Stable} or the {Beta} channel, or install a version from one of them.",
                PluginRefusalSeverity.Blocked
            ),
        };
}
