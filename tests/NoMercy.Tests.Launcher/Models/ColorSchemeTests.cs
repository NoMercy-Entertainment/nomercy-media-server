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

using Avalonia.Styling;
using NoMercy.Launcher.Models;
using Xunit;

namespace NoMercy.Tests.Launcher.Models;

public class ColorSchemeTests
{
    [Theory]
    [InlineData(ColorScheme.System, ColorScheme.Light)]
    [InlineData(ColorScheme.Light, ColorScheme.Dark)]
    [InlineData(ColorScheme.Dark, ColorScheme.System)]
    public void Next_CyclesSystemLightDark(ColorScheme current, ColorScheme next)
    {
        current.Next().Should().Be(next);
    }

    [Fact]
    public void Variant_SystemFollowsTheOs_OthersAreFixed()
    {
        ColorScheme.System.Variant().Should().Be(ThemeVariant.Default);
        ColorScheme.Light.Variant().Should().Be(ThemeVariant.Light);
        ColorScheme.Dark.Variant().Should().Be(ThemeVariant.Dark);
    }

    [Fact]
    public void Settings_WithoutAChoice_FollowTheSystem()
    {
        new TraySettings().ColorScheme.Should().Be(ColorScheme.System);
    }
}
