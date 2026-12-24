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

public class PluginRepositoryEntry
{
    [JsonPropertyName("id")]
    [JsonConverter(typeof(PluginIdJsonConverter))]
    public required Ulid Id { get; init; }

    [JsonPropertyName("name")]
    public required string Name { get; init; }

    [JsonPropertyName("description")]
    public required string Description { get; init; }

    [JsonPropertyName("author")]
    public string? Author { get; init; }

    [JsonPropertyName("projectUrl")]
    public string? ProjectUrl { get; init; }

    /// <summary>
    /// What this costs. Free unless the catalogue says otherwise, so a
    /// repository written before the field existed still reads correctly.
    /// </summary>
    [JsonPropertyName("tier")]
    public PluginTier Tier { get; init; } = PluginTier.Free;

    /// <summary>The publisher's id, which the signature covers; a display name can change.</summary>
    [JsonPropertyName("publisherId")]
    public string? PublisherId { get; init; }

    [JsonPropertyName("category")]
    public string? Category { get; init; }

    /// <summary>The address of the plugin's icon, as the index names it.</summary>
    [JsonPropertyName("icon")]
    public string? Icon { get; init; }

    /// <summary>The page where a person reads about the plugin and its publisher.</summary>
    [JsonPropertyName("storeUrl")]
    public string? StoreUrl { get; init; }

    [JsonPropertyName("versions")]
    public required List<PluginVersionEntry> Versions { get; init; }
}

public class PluginVersionEntry
{
    [JsonPropertyName("version")]
    public required string Version { get; init; }

    [JsonPropertyName("targetAbi")]
    public string? TargetAbi { get; init; }

    [JsonPropertyName("downloadUrl")]
    public required string DownloadUrl { get; init; }

    [JsonPropertyName("checksum")]
    public string? Checksum { get; init; }

    [JsonPropertyName("changelog")]
    public string? Changelog { get; init; }

    [JsonPropertyName("timestamp")]
    public DateTime? Timestamp { get; init; }

    /// <summary>
    /// What this version needs alongside it. Named in the catalogue so the
    /// server can plan an install before downloading anything; the manifest
    /// inside the package is what the gate enforces afterwards.
    /// </summary>
    [JsonPropertyName("dependencies")]
    public List<PluginDependency> Dependencies { get; init; } = [];

    /// <summary>The marketplace's base64 signature over this version's canonical subject.</summary>
    [JsonPropertyName("signature")]
    public string? Signature { get; init; }

    [JsonPropertyName("kid")]
    public string? KeyId { get; init; }

    /// <summary>The release channel. An index that names none lists a stable build.</summary>
    [JsonPropertyName("channel")]
    public string Channel { get; init; } = PluginChannels.Stable;

    /// <summary>What the marketplace signed off for this version, in its order.</summary>
    [JsonPropertyName("capabilities")]
    [JsonConverter(typeof(PluginCapabilityListJsonConverter))]
    public List<string> Capabilities { get; init; } = [];
}
