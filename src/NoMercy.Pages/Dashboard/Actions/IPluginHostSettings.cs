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

namespace NoMercy.Pages.Dashboard.Actions;

/// <summary>
/// Where plugins run: the default, the plugins that differ, and whether any asks for a process of its own.
/// Isolation is "InProcess" or "OutOfProcess".
/// </summary>
public sealed record PluginRuntimeChoice(
    string Isolation,
    IReadOnlyDictionary<string, string> PerPlugin,
    bool AnyOutOfProcess
);

/// <summary>The three owner choices about the plugin host: telemetry, sideloading and where plugins run.</summary>
public interface IPluginHostSettings
{
    /// <summary>Whether crash and resource counters are sent; off until the owner says yes.</summary>
    bool ShareTelemetryCounters();

    PluginWrite SetShareTelemetryCounters(bool share);

    /// <summary>Whether a plugin may be installed from a file.</summary>
    bool DeveloperMode();

    PluginWrite SetDeveloperMode(bool enabled);

    PluginRuntimeChoice Runtime();

    /// <summary>Invalid when an isolation, the default or one for a plugin, is not one the server knows.</summary>
    PluginWrite SetRuntime(string isolation, IReadOnlyDictionary<string, string>? perPlugin);
}
