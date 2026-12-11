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

public sealed class ServerControlViewModelAutoStartFailureTests
{
    private const string Failure = "Could not change this setting. Try again.";

    [Theory]
    [InlineData(true, 200, false)]
    [InlineData(false, 200, true)]
    // No status answer either: the switch goes back to what it showed before.
    [InlineData(true, 500, false)]
    [InlineData(false, 500, true)]
    public async Task ToggleAutoStartAsync_Refused_SaysSoAndShowsTheServersValue(
        bool wanted,
        int statusCode,
        bool real
    )
    {
        (string status, bool shown) = await ToggleAsync(wanted, 500, statusCode, real);

        status.Should().Be(Failure);
        shown.Should().Be(real);
    }

    [Fact]
    public async Task ToggleAutoStartAsync_Accepted_ShowsNoMessage()
    {
        (string status, bool shown) = await ToggleAsync(true, 200, 200, true);

        status.Should().BeEmpty();
        shown.Should().BeTrue();
    }

    private static async Task<(string Status, bool Shown)> ToggleAsync(
        bool wanted,
        int postCode,
        int statusCode,
        bool serverValue
    )
    {
        bool posted = false;
        await using ScriptedManagementServer server = new(request =>
        {
            if (request == "POST /manage/autostart")
            {
                posted = true;
                return (postCode, "{}");
            }

            string value = serverValue switch
            {
                true => "true",
                false => "false",
            };
            return (
                posted switch
                {
                    true => statusCode,
                    false => 200,
                },
                $$"""{"status":"running","auto_start":{{value}}}"""
            );
        });
        using ServerConnection connection = new(server.PipeName);
        await connection.ConnectAsync();
        ServerControlViewModel viewModel = new(connection, new ServerProcessLauncher())
        {
            // The view sets this before it calls the view model.
            AutoStartEnabled = wanted,
        };

        await viewModel.ToggleAutoStartAsync(wanted);

        return (viewModel.ActionStatus, viewModel.AutoStartEnabled);
    }
}
