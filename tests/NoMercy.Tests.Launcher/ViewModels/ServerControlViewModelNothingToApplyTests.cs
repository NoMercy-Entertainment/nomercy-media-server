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

using Newtonsoft.Json;
using NoMercy.Launcher.Services;
using NoMercy.Launcher.ViewModels;
using NoMercy.NmSystem.Information;
using NoMercy.Tests.Launcher.Services;
using Xunit;

namespace NoMercy.Tests.Launcher.ViewModels;

public sealed class ServerControlViewModelNothingToApplyTests
{
    [Theory]
    [InlineData("Server is already up to date.")]
    [InlineData("Binary on disk is already 9.9.9, restart needed.")]
    [InlineData("This server runs in a container. Pull the new image to update it.")]
    public async Task ApplyUpdateAsync_NothingStaged_LeavesServerRunningAndShowsTheAnswer(
        string message
    )
    {
        string answer = JsonConvert.SerializeObject(new { status = "ok", message });

        (string status, string[] requests, int starts) = await RunUpdateAsync(answer);

        requests.Should().NotContain("POST /manage/stop");
        starts.Should().Be(0);
        status.Should().Be(message);
    }

    [Fact]
    public async Task ApplyUpdateAsync_ServerStagedWhereTheLauncherCannotSeeIt_DoesNotStopIt()
    {
        string answer = JsonConvert.SerializeObject(
            new
            {
                status = "ok",
                message = "Update downloaded and staged.",
                path = "/somewhere/else/NoMercyMediaServer_temp",
            }
        );

        (string status, string[] requests, int starts) = await RunUpdateAsync(answer);

        requests.Should().NotContain("POST /manage/stop");
        starts.Should().Be(0);
        status
            .Should()
            .Be("No staged update file was found. The server was not stopped or updated.");
    }

    private static async Task<(string Status, string[] Requests, int Starts)> RunUpdateAsync(
        string updateAnswer
    )
    {
        Directory.CreateDirectory(AppFiles.BinariesPath);
        File.Delete(AppFiles.ServerTempExePath);
        await using ScriptedManagementServer server = new(request =>
            (200, request == "POST /manage/update" ? updateAnswer : "{}")
        );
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
        );
        ServerControlViewModel viewModel = new(connection, launcher);

        await viewModel.ApplyUpdateAsync();

        return (viewModel.ActionStatus, server.Requests.ToArray(), starts);
    }
}
