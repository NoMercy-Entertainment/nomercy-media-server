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

public sealed class ServerControlViewModelOpenAppTests
{
    private const string Running =
        """{"status":"running","server_name":"Test","version":"1.0.0","platform":"windows","architecture":"x64","app_url":"https://app.example.test/"}""";

    private static async Task<List<string>> LaunchAsync(int startStatus)
    {
        await using ScriptedManagementServer server = new(r =>
            r switch
            {
                "GET /manage/status" => (200, Running),
                "POST /manage/app/start" => (startStatus, "{}"),
                _ => (200, "{}"),
            }
        );
        using ServerConnection connection = new(server.PipeName);
        List<string> opened = [];
        // No local app binary here, so the server path is the one under test.
        ServerProcessLauncher launcher = new(null, null, launchApp: _ => Task.FromResult(false));
        ServerControlViewModel model = new(connection, launcher) { OpenUrl = opened.Add };
        await model.RefreshStatusAsync().WaitAsync(TimeSpan.FromSeconds(10));

        await model.LaunchAppAsync().WaitAsync(TimeSpan.FromSeconds(10));

        return opened;
    }

    // The server runs as a service in session 0, so an app it starts never shows on the desktop.
    [Fact]
    public async Task LaunchApp_InstalledApp_StartsItInTheUserSessionNotThroughTheServer()
    {
        await using ScriptedManagementServer server = new(r =>
            r switch
            {
                "GET /manage/status" => (200, Running),
                _ => (200, "{}"),
            }
        );
        using ServerConnection connection = new(server.PipeName);
        int localStarts = 0;
        ServerProcessLauncher launcher = new(
            null,
            null,
            launchApp: _ =>
            {
                localStarts++;
                return Task.FromResult(true);
            }
        );
        ServerControlViewModel model = new(connection, launcher) { OpenUrl = _ => { } };
        await model.RefreshStatusAsync().WaitAsync(TimeSpan.FromSeconds(10));

        await model.LaunchAppAsync().WaitAsync(TimeSpan.FromSeconds(10));

        localStarts.Should().Be(1);
        server.Requests.Should().NotContain("POST /manage/app/start");
    }

    [Fact]
    public async Task LaunchApp_ServerStartsTheApp_OpensNoPage()
    {
        List<string> opened = await LaunchAsync(200);

        opened.Should().BeEmpty();
    }

    [Fact]
    public async Task LaunchApp_NoInstalledApp_OpensTheAppUrlTheServerNamed()
    {
        List<string> opened = await LaunchAsync(500);

        opened.Should().Equal("https://app.example.test/dashboard/system");
    }
}
