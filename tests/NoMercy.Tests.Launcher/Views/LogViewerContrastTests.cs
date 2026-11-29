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
using Avalonia.Media;
using NoMercy.Tests.Common;
using Xunit;

namespace NoMercy.Tests.Launcher.Views;

/// <summary>Log text must stay readable on the surface it sits on (WCAG AA, 4.5 to 1).</summary>
public sealed class LogViewerContrastTests
{
    [Theory]
    [InlineData("verbose")]
    [InlineData("debug")]
    public void LevelText_ContrastsWithTheSurface(string level)
    {
        Contrast(LevelColor(level), Surface()).Should().BeGreaterThanOrEqualTo(4.5);
    }

    [Fact]
    public void ThreadText_ContrastsWithTheSurface()
    {
        string foreground = View()
            .Descendants()
            .Single(element => element.Attribute("Text")?.Value == "{Binding ThreadId}")
            .Attribute("Foreground")!
            .Value;

        Contrast(Resolve(foreground), Surface()).Should().BeGreaterThanOrEqualTo(4.5);
    }

    [Theory]
    [InlineData("fatal", "#DC2626")]
    [InlineData("error", "#EF4444")]
    [InlineData("warning", "#EAB308")]
    public void SevereLevels_KeepTheirColor(string level, string expected)
    {
        LevelColor(level).Should().Be(Color.Parse(expected));
    }

    [Fact]
    public void EveryLevel_HasItsOwnColor()
    {
        string[] levels = ["verbose", "debug", "warning", "error", "fatal"];

        levels
            .Select(LevelColor)
            .Append(StyleColor("TextBlock.level"))
            .Should()
            .OnlyHaveUniqueItems();
    }

    private static Color LevelColor(string level) => StyleColor($"TextBlock.level.{level}");

    private static Color StyleColor(string selector) =>
        Resolve(
            View()
                .Descendants()
                .Single(element => element.Attribute("Selector")?.Value == selector)
                .Elements()
                .Single(setter => setter.Attribute("Property")?.Value == "Foreground")
                .Attribute("Value")!
                .Value
        );

    private static Color Surface() => Resolve("{DynamicResource Launcher-Surface-Brush}");

    private static Color Resolve(string value)
    {
        const string prefix = "{DynamicResource ";
        if (!value.StartsWith(prefix, StringComparison.Ordinal))
            return Color.Parse(value);

        string key = value[prefix.Length..^1];
        string color = new[] { "NmTokens.Dark.axaml", "LauncherLook.Dark.axaml" }
            .SelectMany(file => Load("Theme", file).Descendants())
            .Single(element =>
                element.Attributes().Any(a => a.Name.LocalName == "Key" && a.Value == key)
            )
            .Attribute("Color")!
            .Value;

        return Color.Parse(color);
    }

    private static XDocument View() => Load("Views", "LogViewerView.axaml");

    private static XDocument Load(string folder, string file) =>
        XDocument.Load(RepoPaths.At("src", "NoMercy.Launcher", folder, file));

    private static double Contrast(Color first, Color second)
    {
        double a = Luminance(first);
        double b = Luminance(second);

        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static double Luminance(Color color)
    {
        static double Linear(byte channel)
        {
            double value = channel / 255.0;
            return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
    }
}
