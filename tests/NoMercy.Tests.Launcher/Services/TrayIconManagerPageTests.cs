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

using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Avalonia.Controls.ApplicationLifetimes;
using Moq;
using NoMercy.Launcher.Models;
using NoMercy.Launcher.Services;
using NoMercy.Launcher.ViewModels;
using Xunit;

namespace NoMercy.Tests.Launcher.Services;

public sealed class TrayIconManagerPageTests
{
    private static TrayIconManager Manager(List<LauncherPage> opened) =>
        new(
            new ServerConnection($"nomercy-test-{Guid.NewGuid():N}"),
            new ServerProcessLauncher(),
            Mock.Of<IClassicDesktopStyleApplicationLifetime>()
        )
        {
            ShowPage = opened.Add,
        };

    [Fact]
    public void OnViewLogs_OpensTheLogsPage()
    {
        List<LauncherPage> opened = [];

        Manager(opened).OnViewLogs(null, EventArgs.Empty);

        opened.Should().Equal(LauncherPage.Logs);
    }

    [Theory]
    [InlineData(false, "SignIn", true)]
    [InlineData(false, "Libraries", true)]
    [InlineData(false, "Complete", false)]
    [InlineData(false, null, false)]
    [InlineData(true, "Complete", true)]
    public void ShouldOpenWindow_OpensUnaskedWhileSetupIsNotFinished(
        bool showOnStartup,
        string? setupPhase,
        bool expected
    )
    {
        TrayIconManager.ShouldOpenWindow(showOnStartup, setupPhase).Should().Be(expected);
    }

    [Theory]
    [InlineData(ServerState.Starting, LauncherPage.Logs)]
    [InlineData(ServerState.Running, LauncherPage.Server)]
    public void PageToOpenOnStartup_PicksThePageForTheServerState(
        ServerState state,
        LauncherPage expected
    )
    {
        TrayIconManager.PageToOpenOnStartup(state).Should().Be(expected);
    }

    [Fact]
    public void LauncherPage_MatchesTheRailOrderOfTheMainWindow()
    {
        XDocument window = XDocument.Load(MainWindowPath());

        List<string> rail = window
            .Descendants()
            .Where(element => element.Name.LocalName == "ListBoxItem")
            .Select(element => element.Attribute("Tag")!.Value)
            .ToList();

        rail.Should().Equal(Enum.GetNames<LauncherPage>());
    }

    private static string MainWindowPath([CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(
            Path.Combine(
                Path.GetDirectoryName(thisFile)!,
                "../../../src/NoMercy.Launcher/Views/MainWindow.axaml"
            )
        );
}
