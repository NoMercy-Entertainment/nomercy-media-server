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
using NoMercy.Tests.Common.Ipc;
using Xunit;

namespace NoMercy.Tests.Launcher.ViewModels;

/// <summary>
/// REQUIREMENT: a click on Refresh asks the server to look for a new release first
/// (<c>POST /manage/update/check</c>) and then reads the status, so a newer version shows
/// at once instead of after the server's own six-hour check. An older server has no such
/// route; the click then still refreshes the status.
/// </summary>
public sealed class ServerControlViewModelCheckForUpdatesTests
{
    private const string StatusBody = """
        {
            "status": "running",
            "server_name": "nomercy-test",
            "version": "2.1.0",
            "update_available": true,
            "latest_version": "2.2.0"
        }
        """;

    private static async Task<(
        ServerControlViewModel ViewModel,
        ServerConnection Connection,
        FakeManagementPipeServer Server
    )> ConnectedAsync()
    {
        FakeManagementPipeServer server = new();
        Task<string> connectRequest = server.RunOnceAsync(stream =>
            FakeManagementPipeServer.WriteResponseAsync(
                stream,
                200,
                "OK",
                """{"status":"running"}"""
            )
        );
        ServerConnection connection = new(server.PipeName);
        ServerControlViewModel viewModel = new(connection, new ServerProcessLauncher());
        await connection.ConnectAsync();
        await connectRequest;
        return (viewModel, connection, server);
    }

    [Fact]
    public async Task CheckForUpdatesAndRefreshAsync_AsksTheServerToCheckBeforeReadingTheStatus()
    {
        (
            ServerControlViewModel viewModel,
            ServerConnection connection,
            FakeManagementPipeServer server
        ) = await ConnectedAsync();
        using ServerConnection _ = connection;

        Task<List<string>> requests = server.RunSequenceAsync(
            stream =>
                FakeManagementPipeServer.WriteResponseAsync(
                    stream,
                    200,
                    "OK",
                    """{"update_available":true,"latest_version":"2.2.0","restart_needed":false}"""
                ),
            stream => FakeManagementPipeServer.WriteResponseAsync(stream, 200, "OK", StatusBody)
        );

        await viewModel.CheckForUpdatesAndRefreshAsync();

        List<string> seen = await requests;
        seen.Should().HaveCount(2);
        seen[0].Should().StartWith("POST /manage/update/check");
        seen[1].Should().StartWith("GET /manage/status");
        viewModel.UpdateAvailable.Should().BeTrue();
        viewModel.LatestVersion.Should().Be("2.2.0");
    }

    [Fact]
    public async Task CheckForUpdatesAndRefreshAsync_OldServerAnswers404_StillRefreshesTheStatus()
    {
        (
            ServerControlViewModel viewModel,
            ServerConnection connection,
            FakeManagementPipeServer server
        ) = await ConnectedAsync();
        using ServerConnection _ = connection;

        Task<List<string>> requests = server.RunSequenceAsync(
            stream => FakeManagementPipeServer.WriteResponseAsync(stream, 404, "Not Found", ""),
            stream => FakeManagementPipeServer.WriteResponseAsync(stream, 200, "OK", StatusBody)
        );

        await viewModel.CheckForUpdatesAndRefreshAsync();

        List<string> seen = await requests;
        seen[1].Should().StartWith("GET /manage/status");
        viewModel.ServerName.Should().Be("nomercy-test");
        viewModel.Version.Should().Be("2.1.0");
    }
}
