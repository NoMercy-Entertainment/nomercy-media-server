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

namespace NoMercy.PluginSdk.Telemetry;

/// <summary>
/// Everything this server says about its plugins, and nothing else.
/// <para>
/// There is no member in here for a person, a title, a path or a library. What
/// leaves is which plugin refused what, how often, and on an owner's say-so
/// how often it crashed. That is the whole shape, so anyone can read it and
/// see what they are agreeing to.
/// </para>
/// </summary>
public record PluginTelemetryReport<TEntry>(
    [property: JsonPropertyName("server_id")] Guid ServerId,
    [property: JsonPropertyName("entries")] IReadOnlyList<TEntry> Entries
);

/// <summary>One plugin's day so far. Sent only when the owner opted in.</summary>
public record PluginCounterEntry(
    [property: JsonPropertyName("listing_id")] Ulid ListingId,
    [property: JsonPropertyName("day")] DateOnly Day,
    [property: JsonPropertyName("version")] string Version,
    [property: JsonPropertyName("crash_count")] int Crashes,
    [property: JsonPropertyName("cpu_ceiling_hits")] int CpuCeilingHits,
    [property: JsonPropertyName("memory_ceiling_hits")] int MemoryCeilingHits
);

/// <summary>How often one refusal fired since the last report. The code, never what was being done.</summary>
public record PluginRefusalEntry(
    [property: JsonPropertyName("listing_id")] Ulid ListingId,
    [property: JsonPropertyName("day")] DateOnly Day,
    [property: JsonPropertyName("version")] string Version,
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("count")] int Count
);

/// <summary>A plugin arriving, changing or leaving. Never sent for a sideload.</summary>
public record PluginInstallReport(
    [property: JsonPropertyName("server_id")] Guid ServerId,
    [property: JsonPropertyName("listing_id")] Ulid ListingId,
    [property: JsonPropertyName("version")] string Version,
    [property: JsonPropertyName("scope")] string Scope,
    [property: JsonPropertyName("action")] string Action
);
