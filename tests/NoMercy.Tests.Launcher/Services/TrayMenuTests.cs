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

using Avalonia.Controls;
using NoMercy.Launcher.Services;
using Xunit;

namespace NoMercy.Tests.Launcher.Services;

public sealed class TrayMenuTests
{
    private static List<string> Shown(TrayMenu menu) =>
        menu
            .Menu.Items.OfType<NativeMenuItem>()
            .Where(item => item is not NativeMenuItemSeparator && item.IsVisible)
            .Select(item => item.Header!)
            .ToList();

    [Fact]
    public void ARunningServer_ShowsOneStatusLineAndOnlyStop()
    {
        TrayMenu menu = new(showOnStartup: false);

        menu.Show(ServerState.Running, "", "0.1.481", "2h 3m");

        Shown(menu)
            .Should()
            .Equal(
                "Running · 0.1.481 · up 2h 3m",
                "Open launcher",
                "Logs",
                "Open app",
                "Open dashboard",
                "Stop server",
                "Show window on startup",
                "Quit launcher"
            );
    }

    [Fact]
    public void ADisconnectedServer_SaysSoAndOffersOnlyStart()
    {
        TrayMenu menu = new(showOnStartup: false);

        menu.Show(ServerState.Disconnected, "", null, null);

        // The same word the window and the tray tooltip use.
        Shown(menu).Should().StartWith("Disconnected");
        Shown(menu).Should().Contain("Start server").And.NotContain("Stop server");
    }

    [Fact]
    public void AStartingServer_NamesTheSetupPhase()
    {
        TrayMenu menu = new(showOnStartup: false);

        menu.Show(ServerState.Starting, "Downloading FFmpeg", null, null);

        menu.Status.Header.Should().Be("Starting · Downloading FFmpeg");
    }

    [Fact]
    public void TheStatusLineIsNotAnAction()
    {
        new TrayMenu(showOnStartup: false).Status.IsEnabled.Should().BeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ShowWindowOnStartup_IsACheckedItem(bool showOnStartup)
    {
        TrayMenu menu = new(showOnStartup);

        menu.ShowOnStartup.ToggleType.Should().Be(MenuItemToggleType.CheckBox);
        menu.ShowOnStartup.IsChecked.Should().Be(showOnStartup);
    }

    [Theory]
    [InlineData(WindowState.Minimized, WindowState.Normal)]
    [InlineData(WindowState.Normal, WindowState.Normal)]
    [InlineData(WindowState.Maximized, WindowState.Maximized)]
    public void OpeningFromTheTray_BringsAMinimizedWindowBack(WindowState was, WindowState shown)
    {
        TrayIconManager.StateWhenOpened(was).Should().Be(shown);
    }
}
