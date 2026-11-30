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

public sealed class MaximizedBoundsTests
{
    [Fact]
    public void MaximizedBounds_FillTheWorkAreaAndLeaveTheTaskbar()
    {
        // 1920x1080 screen with a 48 px taskbar at the bottom, 150% scaling.
        PixelRect workArea = new(0, 0, 1920, 1032);

        (PixelPoint position, Size size) = MainWindow.MaximizedBounds(workArea, 1.5);

        position.Should().Be(new PixelPoint(0, 0));
        size.Should().Be(new Size(1280, 688));
    }

    [Fact]
    public void MaximizedBounds_OnASecondMonitor_StartAtThatMonitorsCorner()
    {
        PixelRect workArea = new(1920, 0, 2560, 1400);

        (PixelPoint position, Size size) = MainWindow.MaximizedBounds(workArea, 1.0);

        position.Should().Be(new PixelPoint(1920, 0));
        size.Should().Be(new Size(2560, 1400));
    }
}
