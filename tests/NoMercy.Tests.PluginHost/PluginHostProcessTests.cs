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

using System.Diagnostics;
using FluentAssertions;
using Grpc.Core;
using NoMercy.Plugin.Samples.OwnProcess;
using NoMercy.PluginSdk;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Ipc;
using NoMercy.PluginSdk.OutOfProcess;
using NoMercy.PluginSdk.Quotas;
using Xunit;

namespace NoMercy.Tests.PluginHost;

/// <summary>A real plugin in a real host process, through the server's own launcher.</summary>
[Trait("Category", "Integration")]
public sealed class PluginHostProcessTests : IDisposable
{
    private readonly PluginHostHarness _harness = new();

    public void Dispose() => _harness.Dispose();

    [Fact]
    public async Task A_loaded_plugin_really_starts_in_its_own_process()
    {
        using IPlugin? plugin = await _harness.LoadAsync();

        plugin.Should().NotBeNull(_harness.Log);
        _harness.StartedProcesses().Should().ContainSingle(_harness.Log);
        _harness.StartedProcesses()[0].Should().NotBe(Environment.ProcessId);
    }

    [Fact]
    public async Task A_crashed_plugin_comes_back_in_a_new_process()
    {
        using IPlugin? plugin = await _harness.LoadAsync();
        plugin.Should().NotBeNull(_harness.Log);

        Process.GetProcessById(_harness.StartedProcesses()[0]).Kill();

        await _harness.UntilAsync(() => _harness.StartedProcesses().Count == 2);
        await _harness.UntilAsync(() => _harness.Supervisor.StateOf(_harness.PluginId).Running);
    }

    [Fact]
    public async Task A_plugin_that_keeps_crashing_is_given_up_on()
    {
        using IPlugin? plugin = await _harness.LoadAsync();
        plugin.Should().NotBeNull(_harness.Log);
        _harness.Ask(OwnProcessPlugin.FailOnStartFile);

        Process.GetProcessById(_harness.StartedProcesses()[0]).Kill();

        await _harness.UntilAsync(() => _harness.GaveUp > 0);
        _harness.GaveUp.Should().Be(1);
        _harness.Supervisor.StateOf(_harness.PluginId).Running.Should().BeFalse(_harness.Log);
    }

    [Fact]
    public async Task A_plugin_that_fails_to_start_is_refused_with_its_own_reason()
    {
        _harness.Ask(OwnProcessPlugin.FailOnStartFile);

        IPlugin? plugin = await _harness.LoadAsync();

        plugin.Should().BeNull();
        _harness.Log.Should().Contain("OwnProcessPlugin: asked to fail");
    }

    [Fact]
    public async Task A_plugin_that_hangs_on_start_is_refused_at_the_deadline()
    {
        using PluginHostHarness harness = new(
            new PluginHostOptions { InitializeTimeout = TimeSpan.FromSeconds(3) }
        );
        harness.Ask(OwnProcessPlugin.HangOnStartFile);

        IPlugin? plugin = await harness.LoadAsync();

        plugin.Should().BeNull();
        harness.Log.Should().Contain("did not finish starting within 3 seconds");
    }

    [Fact]
    public async Task A_stopped_plugin_gets_to_finish_its_own_shutdown()
    {
        IPlugin? plugin = await _harness.LoadAsync();
        plugin.Should().NotBeNull(_harness.Log);

        plugin!.Dispose();

        _harness.StoppedProcesses().Should().Equal(_harness.StartedProcesses(), _harness.Log);
        PluginHostHarness.Runs(_harness.StartedProcesses()[0]).Should().BeFalse();
    }

    [Fact]
    public async Task A_plugin_that_hangs_on_stop_is_ended()
    {
        using PluginHostHarness harness = new(
            new PluginHostOptions { ShutdownTimeout = TimeSpan.FromSeconds(1) }
        );
        IPlugin? plugin = await harness.LoadAsync();
        plugin.Should().NotBeNull(harness.Log);
        harness.Ask(OwnProcessPlugin.HangOnStopFile);

        plugin!.Dispose();

        harness.StoppedProcesses().Should().BeEmpty();
        PluginHostHarness.Runs(harness.StartedProcesses()[0]).Should().BeFalse();
    }

    [Fact]
    public async Task A_plugin_that_cannot_be_confined_does_not_run()
    {
        using PluginHostHarness harness = new(sandboxes: new RefusingSandboxes());

        IPlugin? plugin = await harness.LoadAsync();

        plugin.Should().BeNull();
        harness.StartedProcesses().Should().BeEmpty();
        harness.Log.Should().Contain("The process could not be confined.");
    }

    [Fact]
    public async Task A_plugin_process_ends_when_the_server_is_gone()
    {
        PluginProcessLaunchPlan plan = PluginProcessLaunchPlan.For(
            _harness.PluginId,
            typeof(OwnProcessPlugin).Assembly.Location,
            _harness.DataFolder
        );
        ProcessStartInfo start = new(_harness.Path!) { RedirectStandardInput = true };
        foreach ((string name, string value) in plan.Environment)
            start.Environment[name] = value;
        start.Environment[PluginChannelEnvironment.ServerLifeline] = "00:00:10";

        using Process host = Process.Start(start)!;
        using PluginHostChannel channel = new(_harness.PluginId, plan.Token);
        await UntilItListensAsync(channel);

        // What the operating system does to the pipe when the server dies.
        host.StandardInput.Close();

        await host.WaitForExitAsync().WaitAsync(TestDeadlines.SafetyNet);
        host.ExitCode.Should().Be(0);
    }

    private async Task UntilItListensAsync(PluginHostChannel channel)
    {
        PluginCallRequest health = new(
            _harness.PluginId.ToString(),
            "plugin",
            "Health",
            "null",
            null
        );
        using CancellationTokenSource deadline = new(TestDeadlines.SafetyNet);

        while (true)
        {
            try
            {
                await channel.HealthAsync(health);
                return;
            }
            catch (RpcException exception) when (exception.StatusCode == StatusCode.Unavailable)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(50), deadline.Token);
            }
        }
    }

    private sealed class RefusingSandboxes : IPluginSandboxFactory, IPluginSandbox
    {
        public bool Available => true;

        public IPluginSandbox Create(PluginSandboxGrants grants) => this;

        public bool Confine(Process process, PluginQuota quota) => false;
    }
}
