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
using NoMercy.Launcher.Views;
using NoMercy.Tests.Common;
using Xunit;

namespace NoMercy.Tests.Launcher.Views;

/// <summary>Rules the launcher's markup must keep.</summary>
public sealed class LauncherViewRulesTests
{
    [Theory]
    [InlineData(false, "Starts NoMercy MediaServer when you sign in to this computer.")]
    [InlineData(
        true,
        "Starts NoMercy MediaServer when you sign in to this computer. Without a desktop, it starts when the computer starts."
    )]
    public void AutoStartHelper_NamesOnlyTheCurrentSystem(bool linux, string expected)
    {
        ServerControlView.AutoStartHelperText(linux).Should().Be(expected);
    }

    [Fact]
    public void ActionStatus_ScrollsWithTheRowsBelowAGap()
    {
        XElement status = Named("ServerControlView.axaml", "ActionStatusText");

        status.Ancestors().Should().Contain(e => e.Name.LocalName == "ScrollViewer");
        status.Attribute("Margin")!.Value.Should().Be("0,16,0,0");
        status.Attribute("Classes")!.Value.Should().Be("fact-value");
    }

    [Fact]
    public void Accent_UsesNoFluentPurple()
    {
        string app = File.ReadAllText(RepoPaths.At("src", "NoMercy.Launcher", "App.axaml"));

        app.Should().NotContain("#8f00fc").And.Contain("ResourceKey=\"Nm-Accent\"");
    }

    [Theory]
    [InlineData("Border#PopupBorder")]
    [InlineData("ComboBoxItem:selected")]
    [InlineData("ScrollBar /template/ Thumb")]
    public void Styles_CarryTheDropdownAndScrollLook(string selector)
    {
        Selectors().Should().Contain(s => s.Contains(selector, StringComparison.Ordinal));
    }

    [Fact]
    public void TextSelection_UsesTheAccentFamily()
    {
        Styles()
            .Descendants()
            .Should()
            .Contain(e =>
                e.Attribute("Property") != null
                && e.Attribute("Property")!.Value == "SelectionBrush"
            );
    }

    [Theory]
    [InlineData("TextBlock.helper", "FontSize", "{DynamicResource Nm-Font-Size-Sm}")]
    [InlineData("Button.pill", "MinWidth", "{DynamicResource Nm-Space-24}")]
    public void Styles_UseTheBarSizes(string selector, string property, string value)
    {
        Styles()
            .Descendants()
            .Single(e => e.Attribute("Selector")?.Value == selector)
            .Elements()
            .Single(e => e.Attribute("Property")!.Value == property)
            .Attribute("Value")!
            .Value.Should()
            .Be(value);
    }

    [Fact]
    public void LogList_HasAnAccessibleName()
    {
        Named("LogViewerView.axaml", "LogList")
            .Attribute("AutomationProperties.Name")!
            .Value.Should()
            .Be("Log entries");
    }

    [Fact]
    public void LogsStatus_IsAPoliteLiveRegion()
    {
        Named("MainWindow.axaml", "LogsStatusText")
            .Attribute("AutomationProperties.LiveSetting")!
            .Value.Should()
            .Be("Polite");
    }

    [Fact]
    public void SessionsDialog_WaitIsCancelAndNothingElseIsDefault()
    {
        Named("ActiveSessionDialog.axaml", "WaitButton")
            .Attribute("IsCancel")
            ?.Value.Should()
            .Be("True");
        Named("ActiveSessionDialog.axaml", "InterruptButton")
            .Attribute("IsDefault")
            .Should()
            .BeNull();
    }

    [Fact]
    public void Footer_QuitNamesTheLauncher()
    {
        Named("MainWindow.axaml", "QuitButton")
            .Attribute("Content")!
            .Value.Should()
            .Be("Quit launcher");
    }

    private static XElement Named(string file, string name) =>
        XDocument
            .Load(RepoPaths.At("src", "NoMercy.Launcher", "Views", file))
            .Descendants()
            .Single(e => e.Attributes().Any(a => a.Name.LocalName == "Name" && a.Value == name));

    private static XDocument Styles() =>
        XDocument.Load(RepoPaths.At("src", "NoMercy.Launcher", "Styles", "LauncherStyles.axaml"));

    private static IEnumerable<string> Selectors() =>
        Styles().Descendants().Select(e => e.Attribute("Selector")?.Value).OfType<string>();
}
