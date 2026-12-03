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

using Avalonia;
using NoMercy.Launcher.Views;
using Xunit;

namespace NoMercy.Tests.Launcher.Views;

public sealed class WindowPlacementTests
{
    private static readonly PixelRect[] Screens = [new(0, 0, 1920, 1080), new(1920, 0, 1280, 1024)];

    [Fact]
    public void Restore_SavedSpotOnAScreen_ReturnsIt()
    {
        PixelPoint? place = WindowPlacement.Restore(2100, 80, 1024, 720, Screens);

        place.Should().Be(new PixelPoint(2100, 80));
    }

    [Fact]
    public void Restore_ScreenWasUnplugged_ReturnsNull()
    {
        WindowPlacement.Restore(5000, 80, 1024, 720, Screens).Should().BeNull();
    }

    [Fact]
    public void Restore_NothingSaved_ReturnsNull()
    {
        WindowPlacement.Restore(null, null, 1024, 720, Screens).Should().BeNull();
    }

    [Fact]
    public void Restore_OnlyTheCornerShows_ReturnsNull()
    {
        WindowPlacement.Restore(1900, 1060, 1024, 720, Screens).Should().BeNull();
    }
}
