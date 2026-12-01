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

using System.Reflection;
using Avalonia.Controls.ApplicationLifetimes;
using Moq;
using NoMercy.Launcher.ViewModels;
using NoMercy.Launcher.Services;
using Xunit;

namespace NoMercy.Tests.Launcher.Services;

public sealed class TrayIconManagerBootWindowTests
{
    private static TrayIconManager Create(List<LauncherPage> shown, bool bootAnswers) =>
        new(
            new ServerConnection($"nomercy-test-{Guid.NewGuid():N}"),
            new ServerProcessLauncher(),
            Mock.Of<IClassicDesktopStyleApplicationLifetime>(),
            showOnStartup: false
        )
        {
            ServiceInstalled = () => true,
            SetupComplete = () => false,
            ShowPage = shown.Add,
            HideSplash = () => { },
            BootChannelAnswers = _ => Task.FromResult(bootAnswers),
        };

    [Fact]
    public async Task UpdateStatus_BootChannelAnswersBeforeTheManagementApi_OpensTheWindowAtOnce()
    {
        List<LauncherPage> shown = [];

        await Create(shown, bootAnswers: true).UpdateStatusAsync();

        shown.Should().Equal(LauncherPage.Server);
    }

    [Fact]
    public async Task UpdateStatus_NothingAnswers_KeepsTheSplash()
    {
        List<LauncherPage> shown = [];

        await Create(shown, bootAnswers: false).UpdateStatusAsync();

        shown.Should().BeEmpty();
    }

    [Fact]
    public void Launcher_NeverOpensTheAppOnItsOwnDuringSetup()
    {
        typeof(TrayIconManager)
            .GetMethod("TryLaunchAppForSetup", BindingFlags.Instance | BindingFlags.NonPublic)
            .Should()
            .BeNull("Open app is the user's action; setup lives in the Launcher");
    }
}
