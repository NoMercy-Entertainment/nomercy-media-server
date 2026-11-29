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

using System.ComponentModel;
using System.Diagnostics;
using NoMercy.Launcher.Services;
using NoMercy.Launcher.ViewModels;
using NoMercy.Tests.Launcher.Services;
using Xunit;

namespace NoMercy.Tests.Launcher.ViewModels;

public sealed class ServerControlViewModelInstallerNotStartedTests
{
    private const string UserDeclined = "The operation was canceled by the user.";

    [Fact]
    public async Task ApplyInstallerUpdateAsync_InstallerCannotStart_StartsTheServerAgainAndSaysWhy()
    {
        (string status, int starts, int exits, Exception? thrown) = await RunAsync(
            _ => throw new Win32Exception(1223, UserDeclined),
            serverStarts: true
        );

        starts.Should().Be(1);
        exits.Should().Be(0);
        thrown.Should().BeNull();
        status
            .Should()
            .Be(
                $"Update failed: the installer could not be started: {UserDeclined} The previous version was started."
            );
    }

    [Fact]
    public async Task ApplyInstallerUpdateAsync_InstallerAndServerCannotStart_SaysBoth()
    {
        (string status, int starts, _, _) = await RunAsync(
            _ => throw new Win32Exception(1223, UserDeclined),
            serverStarts: false
        );

        starts.Should().Be(1);
        status
            .Should()
            .Be(
                $"Update failed: the installer could not be started: {UserDeclined} The previous version did not start."
            );
    }

    [Fact]
    public async Task ApplyInstallerUpdateAsync_InstallerStarts_ExitsWithoutStartingTheServer()
    {
        (_, int starts, int exits, Exception? thrown) = await RunAsync(
            _ => null,
            serverStarts: true
        );

        thrown.Should().BeNull();
        exits.Should().Be(1);
        starts.Should().Be(0);
    }

    [Fact]
    public async Task ApplyInstallerUpdateAsync_BadSignature_ThrowsTheRefusalAndStartsNothing()
    {
        MadeUpRelease release = new($"test-{Guid.NewGuid():N}") { Signature = "not a signature" };

        (_, int starts, int exits, Exception? thrown) = await RunAsync(
            _ => throw new InvalidOperationException("the installer must not start"),
            serverStarts: true,
            release
        );

        starts.Should().Be(0);
        exits.Should().Be(0);
        // The caller shows this as "Update aborted: <message>".
        thrown
            .Should()
            .BeOfType<InvalidDataException>()
            .Which.Message.Should()
            .Be($"The signature for {release.Version} is not valid, so nothing was installed.");
    }

    private static async Task<(string Status, int Starts, int Exits, Exception? Thrown)> RunAsync(
        Func<ProcessStartInfo, Process?> startInstaller,
        bool serverStarts,
        MadeUpRelease? release = null
    )
    {
        release ??= new($"test-{Guid.NewGuid():N}");
        string cacheDir = Path.Combine(
            AppContext.BaseDirectory,
            $"installer-cache-{Guid.NewGuid():N}"
        );

        try
        {
            await using ScriptedManagementServer server = new(_ => (200, "{}"));
            using ServerConnection connection = new(server.PipeName);
            await connection.ConnectAsync();
            int starts = 0;
            int exits = 0;
            ServerProcessLauncher launcher = new(
                () => Task.FromResult(false),
                _ =>
                {
                    starts++;
                    return Task.FromResult(serverStarts);
                },
                () => false
            );
            ServerControlViewModel viewModel = new(connection, launcher)
            {
                UpdateStartTimeout = TimeSpan.FromSeconds(5),
                InstallerUpdater = release.CreateUpdater(
                    connection,
                    cacheDir,
                    startInstaller,
                    () => exits++
                ),
            };

            Exception? thrown = await Record.ExceptionAsync(() =>
                viewModel.ApplyInstallerUpdateAsync(release.Version)
            );

            return (viewModel.ActionStatus, starts, exits, thrown);
        }
        finally
        {
            if (Directory.Exists(cacheDir))
                Directory.Delete(cacheDir, true);
        }
    }
}
