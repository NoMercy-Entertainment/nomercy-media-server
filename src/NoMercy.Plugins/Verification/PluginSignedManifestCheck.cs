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

namespace NoMercy.PluginSdk.Verification;

/// <summary>
/// Whether the plugin.json inside a package says what the repository signed:
/// the id, version, tier and capability names the server installs it under.
/// </summary>
public static class PluginSignedManifestCheck
{
    public static PluginRefusal? Refuse(PluginManifest manifest, PluginIndexSignature index)
    {
        string? field = MismatchedField(manifest, index);

        if (field is null)
            return null;

        return new(
            PluginRefusalCodes.SignedSubjectMismatch,
            $"{manifest.Name} {manifest.Version}",
            $"The server did not install the package: its plugin.json names another {field} than the repository signed.",
            "The signature covers the id, version, tier and capabilities, so a package that says something else would run as a plugin nobody signed.",
            "Install it again from the repository. If it is refused again, the repository serves a package that does not match its own signed entry; tell its publisher.",
            PluginRefusalSeverity.Blocked
        );
    }

    private static string? MismatchedField(PluginManifest manifest, PluginIndexSignature index)
    {
        if (
            !string.Equals(
                manifest.Id.Value.ToString(),
                index.PluginId,
                StringComparison.OrdinalIgnoreCase
            )
        )
            return "id";
        if (!string.Equals(manifest.Version, index.Version, StringComparison.Ordinal))
            return "version";
        if (!string.Equals(TierName(manifest.Tier), index.Tier, StringComparison.OrdinalIgnoreCase))
            return "tier";
        if (!PluginSignedCapabilityNames.Of(manifest.Capabilities).SetEquals(index.Capabilities))
            return "capability list";

        return null;
    }

    private static string TierName(PluginTier tier) =>
        (tier == PluginTier.Paid) switch
        {
            true => "paid",
            false => "free",
        };
}
