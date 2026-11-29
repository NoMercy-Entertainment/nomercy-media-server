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

        viewModel
            .ActionStatus.Should()
            .Be(
                "The server did not stop and still answers. Nothing was updated or restarted. "
                    + "It was asked to stop, so it may stop later. If it does, press Start Server."
            );
        starts.Should().Be(0);
    }

    [Fact]
    public async Task RestartServerAsync_SilentButProcessRemains_SaysSo()
    {
        await using ScriptedManagementServer server = new(_ => (200, "{}"));
        using ServerConnection connection = new(server.PipeName);
        await connection.ConnectAsync();
        ServerProcessLauncher launcher = new(() => Task.FromResult(false), null, () => true)
        {
            ServerStopTimeout = TimeSpan.FromMilliseconds(200),
            ForceKillTimeout = TimeSpan.FromMilliseconds(200),
        };
        ServerControlViewModel viewModel = new(connection, launcher);

        await viewModel.RestartServerAsync();

        viewModel
            .ActionStatus.Should()
            .Be(
                "The server stopped answering, but its process is still running. It was not started again. "
                    + "If the process ends, press Start Server."
            );
    }

    [Fact]
    public async Task RestartServerAsync_ServerStoppedAfterTheWaitRanOut_StartsItAgain()
    {
        await using ScriptedManagementServer server = new(_ => (200, "{}"));
        using ServerConnection connection = new(server.PipeName);
        await connection.ConnectAsync();
        int starts = 0;
        ServerProcessLauncher launcher = new(
            () => Task.FromResult(false),
            _ =>
            {
                starts++;
                return Task.FromResult(true);
            },
            () => false
        )
        {
            // No time to see the stop during the waits, as with a stop that lands late.
            ServerStopTimeout = TimeSpan.Zero,
            ForceKillTimeout = TimeSpan.Zero,
        };
        ServerControlViewModel viewModel = new(connection, launcher);

        await viewModel.RestartServerAsync();

        starts.Should().Be(1);
        viewModel.ActionStatus.Should().Be("Server restarted");
    }

    [Fact]
    public async Task RestartServerAsync_StartedServerExitsWithoutAnswering_SaysItDidNotStart()
    {
        bool started = false;
        await using ScriptedManagementServer server = new(_ => (started ? 503 : 200, "{}"));
        using ServerConnection connection = new(server.PipeName);
        await connection.ConnectAsync();
        ServerProcessLauncher launcher = new(
            () => Task.FromResult(false),
            _ =>
            {
                started = true;
                return Task.FromResult(true);
            },
            () => false
        )
        {
            ServerStopTimeout = TimeSpan.Zero,
            ForceKillTimeout = TimeSpan.Zero,
        };
        ServerControlViewModel viewModel = new(connection, launcher);

        await viewModel.RestartServerAsync();

        viewModel.ActionStatus.Should().Be("The server was stopped, but it did not start again.");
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
            .WithMessage(
                "The installer was not started. The server did not stop and still answers.*"
            );
    }

    [Theory]
    [InlineData("install/NoMercyMediaServer", true)]
    [InlineData("binaries/NoMercyMediaServer", true)]
    [InlineData("binaries/NoMercyMediaServer.bak", true)]
    [InlineData("other/NoMercyMediaServer", false)]
    [InlineData("binaries-other/NoMercyMediaServer", false)]
    [InlineData(null, true)]
    public void IsOwnServerExecutable_MatchesOnlyItsOwnFolders(string? relative, bool expected)
    {
        string root = Path.Combine(AppContext.BaseDirectory, "made-up-root");
        string? path = relative is null ? null : Path.Combine(root, relative);

        bool own = ServerProcessLauncher.IsOwnServerExecutable(
            path,
            [Path.Combine(root, "install"), Path.Combine(root, "binaries")]
        );

        own.Should().Be(expected);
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
