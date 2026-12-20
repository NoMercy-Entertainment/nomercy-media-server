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

using FluentAssertions;
using NoMercy.Api.DashboardWrites;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.PluginSdk.OutOfProcess;
using NoMercy.PluginSdk.Sideload;
using NoMercy.PluginSdk.Telemetry;
using Xunit;

namespace NoMercy.Tests.Api.Dashboard;

/// <summary>The plugin host settings the page and the old routes share, kept in a folder of their own per test.</summary>
[Trait("Category", "Unit")]
public sealed class PluginHostSettingsTests : IDisposable
{
    private readonly string folder = Path.Combine(
        Path.GetTempPath(),
        "nm-host-settings-" + Guid.NewGuid().ToString("N")
    );

    public void Dispose()
    {
        if (Directory.Exists(folder))
            Directory.Delete(folder, true);
    }

    private PluginHostSettings Settings() => new(folder);

    [Fact]
    public void ShareTelemetryCounters_WithNothingSaved_IsOff()
    {
        Settings().ShareTelemetryCounters().Should().BeFalse();
    }

    [Fact]
    public void SetShareTelemetryCounters_On_IsReadBackAndStoredWhereTheReporterReadsIt()
    {
        PluginWrite write = Settings().SetShareTelemetryCounters(true);

        write.IsDone.Should().BeTrue();
        Settings().ShareTelemetryCounters().Should().BeTrue();
        PluginTelemetryOptions.Load(folder).ShareCounters.Should().BeTrue();
    }

    [Fact]
    public void DeveloperMode_WithNothingSaved_IsOff()
    {
        Settings().DeveloperMode().Should().BeFalse();
    }

    [Fact]
    public void SetDeveloperMode_On_IsStoredWhereTheSideloadCheckReadsIt()
    {
        PluginWrite write = Settings().SetDeveloperMode(true);

        write.IsDone.Should().BeTrue();
        new PluginDeveloperModeFile(folder).Enabled.Should().BeTrue();
    }

    [Fact]
    public void Runtime_WithNothingSaved_IsInProcessWithNoOverrides()
    {
        PluginRuntimeChoice choice = Settings().Runtime();

        choice.Isolation.Should().Be("InProcess");
        choice.PerPlugin.Should().BeEmpty();
        choice.AnyOutOfProcess.Should().BeFalse();
    }

    [Fact]
    public void SetRuntime_OutOfProcessWithOneOverride_IsStoredAndReadBack()
    {
        string plugin = Ulid.NewUlid().ToString();

        PluginWrite write = Settings()
            .SetRuntime("OutOfProcess", new Dictionary<string, string> { [plugin] = "InProcess" });

        write.IsDone.Should().BeTrue();
        PluginRuntimeChoice choice = Settings().Runtime();
        choice.Isolation.Should().Be("OutOfProcess");
        choice.PerPlugin.Should().ContainKey(plugin).WhoseValue.Should().Be("InProcess");
        choice.AnyOutOfProcess.Should().BeTrue();
        PluginRuntimeMode.Load(folder).Default.Should().Be(PluginIsolation.OutOfProcess);
    }

    [Fact]
    public void SetRuntime_AnUnknownIsolation_IsInvalidAndSavesNothing()
    {
        PluginWrite write = Settings().SetRuntime("Sandbox", null);

        write.Status.Should().Be(PluginWriteStatus.Invalid);
        write.Message.Should().Contain("InProcess").And.Contain("OutOfProcess");
        Settings().Runtime().Isolation.Should().Be("InProcess");
    }

    [Fact]
    public void SetRuntime_AnUnknownIsolationForOnePlugin_IsInvalidAndSavesNothing()
    {
        PluginWrite write = Settings()
            .SetRuntime(
                "OutOfProcess",
                new Dictionary<string, string> { [Ulid.NewUlid().ToString()] = "Sandbox" }
            );

        write.Status.Should().Be(PluginWriteStatus.Invalid);
        Settings().Runtime().Isolation.Should().Be("InProcess");
    }
}
