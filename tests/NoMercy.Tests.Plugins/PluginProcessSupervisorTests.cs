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
using NoMercy.PluginSdk.OutOfProcess;
using Xunit;

namespace NoMercy.Tests.Plugins;

/// <summary>
/// Moving a plugin out of the server process is only worth anything if the
/// supervisor keeps one plugin's failure to that plugin.
/// </summary>
[Trait("Category", "Unit")]
public class PluginProcessSupervisorTests
{
    [Fact]
    public async Task ACrashedPlugin_IsStartedAgain()
    {
        CountingLauncher launcher = new();
        PluginProcessSupervisor supervisor = new(launcher);
        Ulid plugin = Ulid.NewUlid();

        await supervisor.StartAsync(plugin);
        await supervisor.OnExitedAsync(plugin, PluginRestartCause.Crashed);

        launcher.Launches.Should().Be(2);
        supervisor.StateOf(plugin).Running.Should().BeTrue();
    }

    /// <summary>
    /// A plugin that crashes on a line it runs at startup crashes again the
    /// instant it is restarted. Without a ceiling the server spends the rest
    /// of its life spawning it.
    /// </summary>
    [Fact]
    public async Task APluginThatKeepsCrashing_IsGivenUpOnRatherThanRespawnedForever()
    {
        CountingLauncher launcher = new();
        PluginProcessSupervisor supervisor = new(launcher, new PluginRestartLedger(limit: 3));
        Ulid plugin = Ulid.NewUlid();

        await supervisor.StartAsync(plugin);

        for (int crash = 0; crash < 10; crash++)
            await supervisor.OnExitedAsync(plugin, PluginRestartCause.Crashed);

        supervisor.StateOf(plugin).GaveUp.Should().BeTrue();
        supervisor.StateOf(plugin).Running.Should().BeFalse();
        launcher.Launches.Should().Be(3);
    }

    /// <summary>The whole point of the boundary.</summary>
    [Fact]
    public async Task OnePluginCrashingOutOfItsLives_LeavesTheOthersRunning()
    {
        CountingLauncher launcher = new();
        PluginProcessSupervisor supervisor = new(launcher, new PluginRestartLedger(limit: 2));
        Ulid broken = Ulid.NewUlid();
        Ulid healthy = Ulid.NewUlid();

        await supervisor.StartAsync(broken);
        await supervisor.StartAsync(healthy);

        for (int crash = 0; crash < 5; crash++)
            await supervisor.OnExitedAsync(broken, PluginRestartCause.Crashed);

        supervisor.StateOf(broken).GaveUp.Should().BeTrue();
        supervisor.StateOf(healthy).Running.Should().BeTrue();
        supervisor.Running.Should().Contain(healthy);
    }

    /// <summary>
    /// A launch that throws is this plugin's failure. Letting it travel up
    /// would take down the loop starting every other plugin at boot.
    /// </summary>
    [Fact]
    public async Task ALaunchThatThrows_DoesNotStopTheOtherPluginsStarting()
    {
        ThrowingLauncher launcher = new();
        PluginProcessSupervisor supervisor = new(launcher);
        Ulid broken = launcher.Broken;
        Ulid healthy = Ulid.NewUlid();

        bool brokenStarted = await supervisor.StartAsync(broken);
        bool healthyStarted = await supervisor.StartAsync(healthy);

        brokenStarted.Should().BeFalse();
        healthyStarted.Should().BeTrue();
        supervisor.StateOf(healthy).Running.Should().BeTrue();
    }

    /// <summary>
    /// A deliberate restart is not a crash. Counting it would let three
    /// updates in an afternoon retire a plugin that never failed.
    /// </summary>
    [Fact]
    public async Task ARequestedRestart_NeverCountsAgainstThePlugin()
    {
        CountingLauncher launcher = new();
        PluginProcessSupervisor supervisor = new(launcher, new PluginRestartLedger(limit: 2));
        Ulid plugin = Ulid.NewUlid();

        await supervisor.StartAsync(plugin);

        for (int restart = 0; restart < 10; restart++)
            await supervisor.OnExitedAsync(plugin, PluginRestartCause.Updated);

        supervisor.StateOf(plugin).GaveUp.Should().BeFalse();
        supervisor.StateOf(plugin).Running.Should().BeTrue();
    }

    /// <summary>Asking for it explicitly is the way back.</summary>
    [Fact]
    public async Task StartingAGivenUpPluginAgain_ClearsItsRecord()
    {
        CountingLauncher launcher = new();
        PluginProcessSupervisor supervisor = new(launcher, new PluginRestartLedger(limit: 1));
        Ulid plugin = Ulid.NewUlid();

        await supervisor.StartAsync(plugin);
        await supervisor.OnExitedAsync(plugin, PluginRestartCause.Crashed);
        supervisor.StateOf(plugin).GaveUp.Should().BeTrue();

        await supervisor.StartAsync(plugin);

        supervisor.StateOf(plugin).GaveUp.Should().BeFalse();
        supervisor.StateOf(plugin).Running.Should().BeTrue();
    }

    [Fact]
    public async Task AProcessThatEndsByItself_IsStartedAgain()
    {
        CountingLauncher launcher = new();
        PluginProcessSupervisor supervisor = new(launcher);
        Ulid plugin = Ulid.NewUlid();

        await supervisor.StartAsync(plugin);
        FakeProcess first = launcher.Last!;
        first.End();
        await launcher.UntilLaunchedAsync(2);

        first.Stops.Should().Be(1, "what the dead process held is let go");
        launcher.Launches.Should().Be(2);
    }

    [Fact]
    public async Task ACrashTooMany_TellsTheOwnerOfThePluginOnce()
    {
        PluginProcessSupervisor supervisor = new(
            new CountingLauncher(),
            new PluginRestartLedger(limit: 2)
        );
        Ulid plugin = Ulid.NewUlid();
        int told = 0;

        await supervisor.StartAsync(
            plugin,
            () =>
            {
                told++;
                return Task.CompletedTask;
            }
        );

        for (int crash = 0; crash < 4; crash++)
            await supervisor.OnExitedAsync(plugin, PluginRestartCause.Crashed);

        told.Should().Be(1);
    }

    [Fact]
    public async Task AStoppedPlugin_IsNotStartedAgainWhenItsProcessEnds()
    {
        CountingLauncher launcher = new();
        PluginProcessSupervisor supervisor = new(launcher);
        Ulid plugin = Ulid.NewUlid();

        await supervisor.StartAsync(plugin);
        FakeProcess process = launcher.Last!;
        await supervisor.StopAsync(plugin);
        process.End();

        // The stop and the watcher take the same turn, so this one sees the watcher's work.
        await supervisor.StopAsync(plugin);

        launcher.Launches.Should().Be(1);
        supervisor.StateOf(plugin).Running.Should().BeFalse();
    }

    [Fact]
    public async Task AStop_CallsOffARestartThatIsStillWaiting()
    {
        CountingLauncher launcher = new();
        PluginProcessSupervisor supervisor = new(launcher, restartDelay: TimeSpan.FromHours(1));
        Ulid plugin = Ulid.NewUlid();

        await supervisor.StartAsync(plugin);
        Task<bool> restart = supervisor.OnExitedAsync(plugin, PluginRestartCause.Crashed);
        await supervisor.StopAsync(plugin);

        (await restart).Should().BeFalse();
        launcher.Launches.Should().Be(1);
    }

    [Fact]
    public async Task AFailedRestart_CountsAsACrashAndEndsInGivingUp()
    {
        CountingLauncher launcher = new() { FailsAfter = 1 };
        PluginProcessSupervisor supervisor = new(launcher, new PluginRestartLedger(limit: 3));
        Ulid plugin = Ulid.NewUlid();

        await supervisor.StartAsync(plugin);
        bool running = await supervisor.OnExitedAsync(plugin, PluginRestartCause.Crashed);

        running.Should().BeFalse();
        supervisor.StateOf(plugin).GaveUp.Should().BeTrue();
        launcher.Launches.Should().Be(3);
    }
}

internal sealed class CountingLauncher : IPluginProcessLauncher
{
    private readonly SemaphoreSlim _launched = new(0);

    public int Launches { get; private set; }

    public int FailsAfter { get; init; } = int.MaxValue;

    public FakeProcess? Last { get; private set; }

    public Task<IPluginHostProcess> LaunchAsync(Ulid pluginId, CancellationToken ct = default)
    {
        Launches++;

        if (Launches > FailsAfter)
            throw new InvalidOperationException("the launch failed");

        Last = new FakeProcess(pluginId);
        _launched.Release();

        return Task.FromResult<IPluginHostProcess>(Last);
    }

    public async Task UntilLaunchedAsync(int times)
    {
        for (int launch = 0; launch < times; launch++)
            (await _launched.WaitAsync(TestDeadlines.SafetyNet)).Should().BeTrue();
    }
}

internal sealed class ThrowingLauncher : IPluginProcessLauncher
{
    public Ulid Broken { get; } = Ulid.NewUlid();

    public Task<IPluginHostProcess> LaunchAsync(Ulid pluginId, CancellationToken ct = default) =>
        pluginId == Broken
            ? throw new InvalidOperationException("the assembly is not there")
            : Task.FromResult<IPluginHostProcess>(new FakeProcess(pluginId));
}

internal sealed class FakeProcess(Ulid pluginId) : IPluginHostProcess
{
    private readonly TaskCompletionSource _exited = new();

    public Ulid PluginId => pluginId;

    public bool IsRunning => !_exited.Task.IsCompleted;

    public Task Exited => _exited.Task;

    public int Stops { get; private set; }

    public PluginProcessUsage? Usage { get; set; }

    public PluginProcessUsage? MeasureUsage() => Usage;

    public void End() => _exited.TrySetResult();

    public Task StopAsync(CancellationToken ct = default)
    {
        Stops++;
        return Task.CompletedTask;
    }
}
