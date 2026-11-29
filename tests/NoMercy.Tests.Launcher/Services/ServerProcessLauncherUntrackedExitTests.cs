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

using NoMercy.Launcher.Services;
using NoMercy.Launcher.ViewModels;
using Xunit;

namespace NoMercy.Tests.Launcher.Services;

public sealed class ServerProcessLauncherUntrackedExitTests
{
    [Fact]
    public async Task WaitForServerExitAsync_UntrackedServerStillAnswers_ReturnsFalse()
    {
        ServerProcessLauncher launcher = new(() => Task.FromResult(true), null, () => false);

        bool exited = await launcher.WaitForServerExitAsync(TimeSpan.FromSeconds(1));

        exited.Should().BeFalse();
    }

    [Fact]
    public async Task WaitForServerExitAsync_EndpointClosedButProcessAlive_ReturnsFalse()
    {
        ServerProcessLauncher launcher = new(() => Task.FromResult(false), null, () => true);

        bool exited = await launcher.WaitForServerExitAsync(TimeSpan.FromSeconds(1));

        exited.Should().BeFalse();
    }

    [Fact]
    public async Task WaitForServerExitAsync_ServerStopsDuringTheWait_ReturnsTrue()
    {
        int probes = 0;
        ServerProcessLauncher launcher = new(
            () => Task.FromResult(++probes < 3),
            null,
            () => false
        );

        bool exited = await launcher.WaitForServerExitAsync(TimeSpan.FromSeconds(10));

        exited.Should().BeTrue();
        probes.Should().Be(3);
    }

    [Fact]
    public async Task RestartServerAsync_ServerNeverStops_SaysSoAndStartsNothing()
    {
        await using ScriptedManagementServer server = new(_ => (200, "{}"));
        using ServerConnection connection = new(server.PipeName);
        await connection.ConnectAsync();
        int starts = 0;
        ServerControlViewModel viewModel = new(connection, NeverStops(() => starts++));

        await viewModel.RestartServerAsync();

        viewModel.ActionStatus.Should().Be("The server did not stop. Nothing was changed.");
        starts.Should().Be(0);
    }

    [Fact]
    public async Task ShutdownAllAsync_ServerNeverStops_Throws()
    {
        using ServerConnection connection = new($"nomercy-test-{Guid.NewGuid():N}");
        InstallerUpdater updater = new(connection);

        Func<Task> shutdown = () => updater.ShutdownAllAsync(connection, NeverStops(() => { }));

        await shutdown
            .Should()
            .ThrowAsync<InvalidOperationException>()
            .WithMessage("The server did not stop, so the installer was not started.");
    }

    private static ServerProcessLauncher NeverStops(Action onStart) =>
        new(
            () => Task.FromResult(true),
            _ =>
            {
                onStart();
                return Task.FromResult(true);
            },
            () => true
        )
        {
            ServerStopTimeout = TimeSpan.FromMilliseconds(200),
            ForceKillTimeout = TimeSpan.FromMilliseconds(200),
        };
}
