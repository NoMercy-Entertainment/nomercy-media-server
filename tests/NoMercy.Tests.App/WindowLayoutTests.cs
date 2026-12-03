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

using NoMercy.App;
using Xunit;

namespace NoMercy.Tests.App;

public sealed class WindowLayoutTests
{
    [Fact]
    public void For_SignIn_UsesTheCompactWindowThatCanShrinkBelowTheAppMinimum()
    {
        WindowLayout layout = WindowLayout.For(true);

        layout.Should().Be(WindowLayout.SignIn);
        layout.MinWidth.Should().BeLessThan(WindowLayout.Main.MinWidth);
        layout.MinHeight.Should().BeLessThan(WindowLayout.Main.MinHeight);
        layout.Height.Should().BeGreaterThanOrEqualTo(layout.Width - 100);
    }

    [Fact]
    public void For_NotSignIn_KeepsTheAppWindowAsItWas()
    {
        WindowLayout.For(false).Should().Be(new WindowLayout(1616, 939, 1296, 759));
    }

    [Fact]
    public void SignIn_NeverStartsLargerThanItsOwnMinimumAllows()
    {
        WindowLayout layout = WindowLayout.SignIn;

        layout.Width.Should().BeGreaterThanOrEqualTo(layout.MinWidth);
        layout.Height.Should().BeGreaterThanOrEqualTo(layout.MinHeight);
    }
}
