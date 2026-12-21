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
/// The one place that decides which catalog version is newest and whether it
/// is newer than what is installed. The catalog endpoint and the update notice
/// both read it, so they cannot disagree about "update available".
/// </summary>
public static class PluginVersionRules
{
    /// <summary>The newest version the owner's chosen channel lets through.</summary>
    public static PluginVersionEntry? Newest(PluginRepositoryEntry entry, string channel) =>
        entry
            .Versions.Where(version => PluginChannels.Offers(channel, version.Channel))
            .OrderByDescending(Sortable)
            .FirstOrDefault();

    /// <summary>
    /// A version that does not parse sorts below every one that does, rather
    /// than throwing. One malformed entry in someone else's index must not take
    /// the whole catalog down.
    /// </summary>
    public static Version Sortable(PluginVersionEntry entry) =>
        Version.TryParse(entry.Version, out Version? parsed) ? parsed : new(0, 0);

    public static bool IsNewer(string? candidate, string? installed)
    {
        if (string.IsNullOrWhiteSpace(candidate) || string.IsNullOrWhiteSpace(installed))
            return false;

        return Version.TryParse(candidate, out Version? offered)
            && Version.TryParse(installed, out Version? present)
            && offered > present;
    }
}
