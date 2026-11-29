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
using NoMercy.NmSystem.Information;
using NoMercy.Tests.Launcher.Services;
using Xunit;

namespace NoMercy.Tests.Launcher.ViewModels;

public sealed class ServerControlViewModelUpdateRollbackTests
{
    private static string BackupPath => AppFiles.ServerExePath + ".bak";

    [Fact]
    public async Task ApplyUpdateAsync_NewServerNeverAnswers_RestoresAndStartsTheOldOne()
    {
        (string status, List<string> started) = await RunUpdateAsync(newServerAnswers: false);

        (await File.ReadAllTextAsync(AppFiles.ServerExePath)).Should().Be("old");
        started.Should().Equal("new", "old");
        status
            .Should()
            .Be(
                "Update failed: the new server did not start. The previous version was restored and started. "
                    + "The new version may have changed the database. No database was restored. "
                    + $"Backups made before a database migration are in {Path.Combine(AppFiles.DataPath, "backups")}."
            );
    }

    [Fact]
    public async Task ApplyUpdateAsync_NewServerAliveButSilent_WaitsAndKeepsTheBackup()
    {
        Directory.CreateDirectory(AppFiles.BinariesPath);
        File.Delete(BackupPath);
        await File.WriteAllTextAsync(AppFiles.ServerExePath, "old");
        await File.WriteAllTextAsync(AppFiles.ServerTempExePath, "new");

        bool answering = false;
        bool alive = false;
        int starts = 0;
        await using ScriptedManagementServer server = new(request =>
            request == "GET /manage/status" && alive && !Volatile.Read(ref answering)
                ? (503, "")
                : (200, request == "POST /manage/update" ? """{"status":"ok"}""" : "{}")
        );
        using ServerConnection connection = new(server.PipeName);
        await connection.ConnectAsync();
        ServerProcessLauncher launcher = new(
            () => Task.FromResult(false),
            _ =>
            {
                starts++;
                alive = true;
                return Task.FromResult(true);
            },
            () => alive
        )
        {
            ServerStopTimeout = TimeSpan.FromSeconds(2),
        };
        ServerControlViewModel viewModel = new(connection, launcher)
        {
            UpdateStartTimeout = TimeSpan.FromSeconds(1),
        };

        Task update = viewModel.ApplyUpdateAsync();
        DateTime deadline = DateTime.UtcNow.AddSeconds(15);
        while (
            !update.IsCompleted
            && !viewModel.ActionStatus.Contains("still starting")
            && DateTime.UtcNow < deadline
        )
            await Task.Delay(100);

        viewModel
            .ActionStatus.Should()
            .Be(
                "The updated server is still starting. This can take a long time. The previous version is kept until the new server answers. "
                    + "Do not end the server process: the launcher would then restore the previous version, which may not be able to read the changed database. "
                    + "To close only the launcher, choose Quit in its tray menu."
            );
        update.IsCompleted.Should().BeFalse();
        File.Exists(BackupPath).Should().BeTrue();
        (await File.ReadAllTextAsync(AppFiles.ServerExePath)).Should().Be("new");

        Volatile.Write(ref answering, true);
        await update.WaitAsync(TimeSpan.FromSeconds(15));

        viewModel.ActionStatus.Should().Be("Update complete");
        File.Exists(BackupPath).Should().BeFalse();
        starts.Should().Be(1);
    }

    [Fact]
    public async Task ApplyUpdateAsync_NewServerAnswers_KeepsItAndDropsTheBackup()
    {
        (string status, List<string> started) = await RunUpdateAsync(newServerAnswers: true);

        (await File.ReadAllTextAsync(AppFiles.ServerExePath)).Should().Be("new");
        File.Exists(BackupPath).Should().BeFalse();
        started.Should().Equal("new");
        status.Should().Be("Update complete");
    }

    private static async Task<(string Status, List<string> Started)> RunUpdateAsync(
        bool newServerAnswers
    )
    {
        Directory.CreateDirectory(AppFiles.BinariesPath);
        File.Delete(BackupPath);
        await File.WriteAllTextAsync(AppFiles.ServerExePath, "old");
        await File.WriteAllTextAsync(AppFiles.ServerTempExePath, "new");

        // The fake "starts" whatever the server file holds, and answers as that version.
        string running = "old";
        List<string> started = [];
        await using ScriptedManagementServer server = new(request =>
            request == "GET /manage/status" && running == "new" && !newServerAnswers
                ? (503, "")
                : (200, request == "POST /manage/update" ? """{"status":"ok"}""" : "{}")
        );
        using ServerConnection connection = new(server.PipeName);
        await connection.ConnectAsync();
        ServerProcessLauncher launcher = new(
            () => Task.FromResult(false),
            async _ =>
            {
                running = await File.ReadAllTextAsync(AppFiles.ServerExePath);
                started.Add(running);
                return true;
            },
            () => false
        );
        ServerControlViewModel viewModel = new(connection, launcher)
        {
            UpdateStartTimeout = TimeSpan.FromSeconds(5),
        };

        await viewModel.ApplyUpdateAsync();

        return (viewModel.ActionStatus, started);
    }
}
