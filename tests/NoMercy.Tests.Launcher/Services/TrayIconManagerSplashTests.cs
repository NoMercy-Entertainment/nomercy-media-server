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

using Avalonia.Controls.ApplicationLifetimes;
using Moq;
using Newtonsoft.Json;
using NoMercy.Launcher.Models;
using NoMercy.Launcher.Services;
using Xunit;

namespace NoMercy.Tests.Launcher.Services;

public sealed class TrayIconManagerSplashTests
{
    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, true)]
    [InlineData(false, false, true)]
    [InlineData(false, true, false)]
    public void ShouldShowSplash_ShowsWheneverTheWindowIsGoingToOpen(
        bool showOnStartup,
        bool setupComplete,
        bool expected
    )
    {
        TrayIconManager.ShouldShowSplash(showOnStartup, setupComplete).Should().Be(expected);
    }

    [Theory]
    [InlineData(true, false, 1)]
    [InlineData(false, false, 1)]
    [InlineData(false, true, 0)]
    public void ShowSplashIfNeeded_ShowsOnceBeforeAnyServerContact(
        bool showOnStartup,
        bool setupComplete,
        int expectedShown
    )
    {
        int shown = 0;
        TrayIconManager manager = new(
            new ServerConnection($"nomercy-test-{Guid.NewGuid():N}"),
            new ServerProcessLauncher(),
            Mock.Of<IClassicDesktopStyleApplicationLifetime>(),
            showOnStartup
        )
        {
            SetupComplete = () => setupComplete,
            ShowSplash = () => shown++,
        };

        manager.ShowSplashIfNeeded();

        shown.Should().Be(expectedShown);
    }

    [Fact]
    public void TraySettings_RemembersThatSetupIsComplete()
    {
        TraySettings settings = JsonConvert.DeserializeObject<TraySettings>(
            """{ "setup_complete": true }"""
        )!;

        settings.SetupComplete.Should().BeTrue();
        new TraySettings().SetupComplete.Should().BeFalse("a fresh install has not finished setup");
    }
}
