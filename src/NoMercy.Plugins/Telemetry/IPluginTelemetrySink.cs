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

namespace NoMercy.PluginSdk.Telemetry;

/// <summary>Where a report goes. Each answer says whether nomercy.tv accepted it.</summary>
public interface IPluginTelemetrySink
{
    Task<bool> SendCountersAsync(
        PluginTelemetryReport<PluginCounterEntry> report,
        CancellationToken ct = default
    );

    Task<bool> SendRefusalsAsync(
        PluginTelemetryReport<PluginRefusalEntry> report,
        CancellationToken ct = default
    );

    Task<bool> SendInstallAsync(PluginInstallReport report, CancellationToken ct = default);
}

/// <summary>Which allowance a plugin went past.</summary>
public enum PluginCeiling
{
    Cpu,
    Memory,
}

/// <summary>How often a plugin crashed, and how often it went past a ceiling.</summary>
public interface IPluginCrashCounter
{
    void RecordCrash(Ulid pluginId);

    void RecordCeilingHit(Ulid pluginId, PluginCeiling ceiling);

    int CrashesFor(Ulid pluginId);

    int CeilingHitsFor(Ulid pluginId, PluginCeiling ceiling);

    /// <summary>Starts the next day. A count that never resets is a total, not a day.</summary>
    void Reset();
}
