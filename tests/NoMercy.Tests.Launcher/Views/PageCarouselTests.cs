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
using Avalonia.Input;
using NoMercy.Launcher.Views;
using Xunit;

namespace NoMercy.Tests.Launcher.Views;

public sealed class PageCarouselTests
{
    // Only the rail changes the page. A key another control ignores must not.
    [Theory]
    [InlineData(Key.Left)]
    [InlineData(Key.Right)]
    [InlineData(Key.Up)]
    [InlineData(Key.Down)]
    public void KeysThatReachThePages_DoNotChangeThePage(Key key)
    {
        PageCarousel pages = new()
        {
            ItemsSource = new[] { new Border(), new Border(), new Border() },
            SelectedIndex = 1,
        };
        KeyEventArgs args = new() { RoutedEvent = InputElement.KeyDownEvent, Key = key };

        pages.RaiseEvent(args);

        pages.SelectedIndex.Should().Be(1);
        args.Handled.Should().BeFalse();
    }
}
