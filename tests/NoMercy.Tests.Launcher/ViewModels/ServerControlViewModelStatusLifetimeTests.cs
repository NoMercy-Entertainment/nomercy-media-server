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
using NoMercy.Tests.Launcher.Services;
using Xunit;

namespace NoMercy.Tests.Launcher.ViewModels;

public sealed class ServerControlViewModelStatusLifetimeTests
{
    private const string Running =
        """{"status":"running","server_name":"Test","version":"1.0.0","platform":"windows","architecture":"x64","app_url":"https://app.example.test/"}""";

    private static ScriptedManagementServer Server() =>
        new(r =>
            r switch
            {
                "GET /manage/status" => (200, Running),
                "POST /manage/app/start" => (200, "{}"),
                _ => (200, "{}"),
            }
        );

    private static async Task<ServerControlViewModel> LaunchedAsync(
        ScriptedManagementServer server,
        TimeSpan lifetime
    )
    {
        ServerControlViewModel model = new(
            new ServerConnection(server.PipeName),
            new ServerProcessLauncher()
        )
        {
            OpenUrl = _ => { },
            SuccessStatusLifetime = lifetime,
        };
        await model.RefreshStatusAsync().WaitAsync(TimeSpan.FromSeconds(10));
        await model.LaunchAppAsync().WaitAsync(TimeSpan.FromSeconds(10));
        return model;
    }

    [Fact]
    public async Task LaunchApp_Succeeds_ClearsTheStatusAfterItsLifetime()
    {
        await using ScriptedManagementServer server = Server();
        ServerControlViewModel model = await LaunchedAsync(server, TimeSpan.FromMilliseconds(100));

        model.ActionStatus.Should().Be("App launched");
        await Task.Delay(600);

        model.ActionStatus.Should().BeEmpty();
    }

    [Fact]
    public async Task LaunchApp_Succeeds_KeepsTheStatusInsideItsLifetime()
    {
        await using ScriptedManagementServer server = Server();
        ServerControlViewModel model = await LaunchedAsync(server, TimeSpan.FromMinutes(5));

        await Task.Delay(200);

        model.ActionStatus.Should().Be("App launched");
    }

    [Fact]
    public async Task LaunchApp_StatusReplacedMeanwhile_IsNotCleared()
    {
        await using ScriptedManagementServer server = Server();
        ServerControlViewModel model = await LaunchedAsync(server, TimeSpan.FromMilliseconds(300));

        model.ActionStatus = "Stopping server...";
        await Task.Delay(800);

        model.ActionStatus.Should().Be("Stopping server...");
    }
}
