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

using NoMercy.Pages.Dashboard.Actions;
using NoMercy.PluginSdk.OutOfProcess;
using NoMercy.PluginSdk.Sideload;
using NoMercy.PluginSdk.Telemetry;

namespace NoMercy.Api.DashboardWrites;

/// <summary>
/// The plugin host settings, read and saved in the files the telemetry reporter, the sideload check and the
/// plugin loader read. The old routes and the page call the same steps.
/// </summary>
/// <param name="folder">Where the files live; the plugin config folder when null.</param>
public sealed class PluginHostSettings(string? folder = null) : IPluginHostSettings
{
    public bool ShareTelemetryCounters() => PluginTelemetryOptions.Load(folder).ShareCounters;

    public PluginWrite SetShareTelemetryCounters(bool share)
    {
        new PluginTelemetryOptions(share).Save(folder);

        return PluginWrite.Done("Telemetry setting saved");
    }

    public bool DeveloperMode() => new PluginDeveloperModeStore(folder).Read().Enabled;

    public PluginWrite SetDeveloperMode(bool enabled)
    {
        new PluginDeveloperModeStore(folder).Write(enabled);

        return PluginWrite.Done("Developer mode saved");
    }

    public PluginRuntimeChoice Runtime()
    {
        PluginRuntimeMode mode = PluginRuntimeMode.Load(folder);

        return new(
            mode.Default.ToString(),
            (mode.PerPlugin ?? new Dictionary<string, PluginIsolation>()).ToDictionary(
                pair => pair.Key,
                pair => pair.Value.ToString()
            ),
            mode.AnyOutOfProcess
        );
    }

    public PluginWrite SetRuntime(string isolation, IReadOnlyDictionary<string, string>? perPlugin)
    {
        if (!Enum.TryParse(isolation, ignoreCase: true, out PluginIsolation chosen))
            return Unknown();

        Dictionary<string, PluginIsolation> overrides = [];

        foreach ((string plugin, string value) in perPlugin ?? new Dictionary<string, string>())
        {
            if (!Enum.TryParse(value, ignoreCase: true, out PluginIsolation one))
                return Unknown();

            overrides[plugin] = one;
        }

        new PluginRuntimeMode(chosen, overrides).Save(folder);

        return PluginWrite.Done("Runtime mode saved");
    }

    private static PluginWrite Unknown() =>
        PluginWrite.Invalid(
            $"A plugin runs either {nameof(PluginIsolation.InProcess)} or {nameof(PluginIsolation.OutOfProcess)}."
        );
}
