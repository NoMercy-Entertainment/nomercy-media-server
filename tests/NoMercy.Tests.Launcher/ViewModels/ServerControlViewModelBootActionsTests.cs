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

namespace NoMercy.Tests.Launcher.ViewModels;

public sealed class ServerControlViewModelBootActionsTests
{
    private static ServerControlViewModel Create() =>
        new(new ServerConnection("nomercy-test-no-such-pipe"), new ServerProcessLauncher());

    [Fact]
    public void ServerRunning_HidesStartServer()
    {
        ServerControlViewModel model = Create();
        model.IsServerStopped.Should().BeTrue();

        model.IsServerRunning = true;

        model.IsServerStopped.Should().BeFalse();
    }

    [Fact]
    public async Task RefreshStatus_BootChannelAnswersButNoManagementApi_ShowsStartingAndNoStartButton()
    {
        ServerControlViewModel model = Create();
        model.SignIn.Apply(new());

        await model.RefreshStatusAsync();

        model.ServerStatus.Should().Be("Starting");
        model.IsServerStopped.Should().BeFalse();
    }

    [Fact]
    public async Task RefreshStatus_NothingAnswers_ShowsDisconnectedAndStartServer()
    {
        ServerControlViewModel model = Create();

        await model.RefreshStatusAsync();

        model.ServerStatus.Should().Be("Disconnected");
        model.IsServerStopped.Should().BeTrue();
    }

    [Fact]
    public void ViewLogs_AsksTheWindowToShowTheLogsPage()
    {
        ServerControlViewModel model = Create();
        int shown = 0;
        model.ShowLogs = () => shown++;
        model.SignIn.Apply(new());
        model.SignIn.ShowDialog.Should().BeTrue();

        model.ViewLogs();

        shown.Should().Be(1);
        model.SignIn.ShowDialog.Should().BeFalse("the logs are the page now, not the dialog");
    }

    [Fact]
    public void MainViewModel_ViewLogs_SelectsTheLogsTab()
    {
        MainViewModel main = new(
            new ServerConnection("nomercy-test-no-such-pipe"),
            new ServerProcessLauncher()
        );

        main.ServerControlViewModel.ViewLogs();

        main.SelectedTabIndex.Should().Be(3);
    }
}
