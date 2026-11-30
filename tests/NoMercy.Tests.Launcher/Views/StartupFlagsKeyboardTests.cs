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

using System.Xml.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using NoMercy.Launcher.Views;
using NoMercy.Tests.Common;
using Xunit;

namespace NoMercy.Tests.Launcher.Views;

public sealed class StartupFlagsKeyboardTests
{
    [Theory]
    [InlineData("Focusable", "True")]
    [InlineData("AutomationProperties.Name", "Startup arguments and flags")]
    public void StartupPage_CanBeReachedByKeyboard(string attribute, string value)
    {
        XElement rows = XDocument
            .Load(RepoPaths.At("src", "NoMercy.Launcher", "Views", "StartupArgumentsView.axaml"))
            .Descendants()
            .Single(e =>
                e.Attributes().Any(a => a.Name.LocalName == "Name" && a.Value == "FormRows")
            );

        ((string?)rows.Attribute(attribute)).Should().Be(value);
    }

    // An unhandled one reaches the page carousel, which then changes the page.
    [Theory]
    [InlineData(Key.Up)]
    [InlineData(Key.Down)]
    [InlineData(Key.Left)]
    [InlineData(Key.Right)]
    [InlineData(Key.Home)]
    [InlineData(Key.End)]
    public void StartupPage_KeepsTheScrollKeys(Key key)
    {
        ScrollViewer rows = new StartupArgumentsView().FindControl<ScrollViewer>("FormRows")!;
        KeyEventArgs args = new() { RoutedEvent = InputElement.KeyDownEvent, Key = key };

        rows.RaiseEvent(args);

        args.Handled.Should().BeTrue();
    }
}
