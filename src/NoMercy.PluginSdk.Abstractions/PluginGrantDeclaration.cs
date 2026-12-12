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

using System.Text.Json.Serialization;

namespace NoMercy.PluginSdk.Abstractions;

/// <summary>
/// One thing a manifest asks the owner to grant in the same approval as the
/// rest of its capabilities, instead of asking at runtime.
/// </summary>
public class PluginGrantDeclaration
{
    /// <summary>A kind from <see cref="PluginGrantKind"/>.</summary>
    [JsonPropertyName("kind")]
    public string Kind { get; init; } = string.Empty;

    [JsonPropertyName("value")]
    public string Value { get; init; } = string.Empty;

    /// <summary>Shown to the owner beside the grant.</summary>
    [JsonPropertyName("reason")]
    public string Reason { get; init; } = string.Empty;
}

/// <summary>
/// What a manifest's grant list may say, checked the same way wherever a
/// manifest is read.
/// </summary>
public static class PluginGrantDeclarations
{
    private const string CapabilityPrefix = "capability.";

    /// <summary>
    /// Every reason the list cannot be honored, or none. An absent or empty
    /// list is always fine: it is how every plugin before ABI 13.1 reads.
    /// </summary>
    public static IReadOnlyList<string> Problems(PluginCapabilities? capabilities)
    {
        List<string> problems = [];

        foreach (PluginGrantDeclaration grant in capabilities?.Grants ?? [])
        {
            if (string.IsNullOrWhiteSpace(grant.Kind) || string.IsNullOrWhiteSpace(grant.Value))
            {
                problems.Add(
                    "capabilities.grants lists a grant with an empty kind or value. Each grant needs both."
                );
                continue;
            }

            if (!IsKnownKind(grant.Kind))
                problems.Add(
                    $"capabilities.grants lists the kind '{grant.Kind}', which a plugin cannot be granted. Use network.host, player.source, library.write, guest.access or capability.<name>."
                );
            else if (!CanBeGranted(grant.Kind, grant.Value))
                problems.Add(
                    $"capabilities.grants lists guest.access with the value '{grant.Value}'. A guest can hold {GuestPermission.GrantableText} only."
                );
        }

        return problems;
    }

    /// <summary>False for a value no owner may give, whoever asks: a guest right that is not named in <see cref="GuestPermission"/>.</summary>
    public static bool CanBeGranted(string kind, string value) =>
        !string.Equals(kind, PluginGrantKind.GuestAccess, StringComparison.OrdinalIgnoreCase)
        || GuestPermission.IsGrantable(value);

    public static bool IsKnownKind(string kind)
    {
        if (
            kind
            is PluginGrantKind.NetworkHost
                or PluginGrantKind.PlayerSource
                or PluginGrantKind.LibraryWrite
                or PluginGrantKind.GuestAccess
        )
            return true;

        if (!kind.StartsWith(CapabilityPrefix, StringComparison.Ordinal))
            return false;

        string name = kind[CapabilityPrefix.Length..];

        return PluginCapabilityVocabulary.ByName(name) is not null
            || PluginCapability.IsKnown(name);
    }
}
