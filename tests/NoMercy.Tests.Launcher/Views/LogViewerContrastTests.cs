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
    private const string RowStateSelector =
        "ListBox#LogList > ListBoxItem:pointerover TextBlock.quiet, ListBox#LogList > ListBoxItem:selected TextBlock.quiet, "
        + "ListBox#LogList > ListBoxItem:pointerover TextBlock.level.verbose, ListBox#LogList > ListBoxItem:selected TextBlock.level.verbose";

    [Theory]
    [InlineData("verbose")]
    [InlineData("debug")]
    [InlineData("warning")]
    [InlineData("error")]
    [InlineData("fatal")]
    public void LevelText_ContrastsWithTheSurface(string level)
    {
        Contrast(LevelColor(level), Surface()).Should().BeGreaterThanOrEqualTo(4.5);
    }

    [Theory]
    [InlineData("debug")]
    [InlineData("warning")]
    [InlineData("error")]
    [InlineData("fatal")]
    public void LevelText_ContrastsOnTintedRows(string level)
    {
        foreach (Color row in TintedRows())
            Contrast(LevelColor(level), row).Should().BeGreaterThanOrEqualTo(4.5);
    }

    [Fact]
    public void InformationText_ContrastsOnEveryRow()
    {
        foreach (Color row in TintedRows().Append(Surface()))
            Contrast(StyleColor("TextBlock.level"), row).Should().BeGreaterThanOrEqualTo(4.5);
    }

    [Theory]
    [InlineData("{Binding ThreadId}")]
    [InlineData("{Binding Time, StringFormat={}{0:HH:mm:ss.fff}}")]
    public void QuietText_IsGrayAtRestAndReadable(string text)
    {
        View()
            .Descendants()
            .Single(element => element.Attribute("Text")?.Value == text)
            .Attribute("Classes")!
            .Value.Should()
            .Contain("quiet");
        Color resting = StyleColor("TextBlock.quiet");

        resting.Should().Be(Resolve("{DynamicResource Nm-Text-Secondary-Brush}"));
        Contrast(resting, Surface()).Should().BeGreaterThanOrEqualTo(4.5);
    }

    [Fact]
    public void QuietAndVerboseText_ContrastsOnTintedRows()
    {
        Color color = StyleColor(RowStateSelector);

        color.Should().Be(Resolve("{DynamicResource Nm-Gray-11-Brush}"));
        foreach (Color row in TintedRows())
            Contrast(color, row).Should().BeGreaterThanOrEqualTo(4.5);
    }

    [Fact]
    public void PlaceholderText_ContrastsWithTheFieldAlsoHovered()
    {
        Color placeholder = Resolve(
            Load("Styles", "LauncherStyles.axaml")
                .Descendants()
                .Single(e => e.Attribute("Property")?.Value == "PlaceholderForeground")
                .Attribute("Value")!
                .Value
        );

        foreach (Color field in TintedRows())
            Contrast(placeholder, field).Should().BeGreaterThanOrEqualTo(4.5);
    }

    [Theory]
    [InlineData("fatal")]
    [InlineData("error")]
    public void SevereLevels_UseTheReadableRed(string level)
    {
        LevelColor(level).Should().Be(Resolve("{DynamicResource Nm-Red-11-Brush}"));
    }

    [Fact]
    public void Warning_KeepsItsColor()
    {
        LevelColor("warning").Should().Be(Color.Parse("#EAB308"));
    }

    // The hover and selected tint, and the stronger selected plus hover tint, over the surface.
    private static IEnumerable<Color> TintedRows() =>
        new[] { "Launcher-Hover-Brush", "Launcher-Pressed-Brush" }.Select(key =>
            Over(Resolve($"{{DynamicResource {key}}}"), Surface())
        );

    private static Color Over(Color tint, Color under)
    {
        byte Mix(byte top, byte bottom) =>
            (byte)Math.Round(bottom + (top - bottom) * (tint.A / 255.0));

        return Color.FromRgb(Mix(tint.R, under.R), Mix(tint.G, under.G), Mix(tint.B, under.B));
    }

    [Fact]
    public void EveryLevel_HasItsOwnColor()
    {
        string[] levels = ["verbose", "debug", "warning", "error"];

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
        XElement resource = new[] { "NmTokens.Dark.axaml", "LauncherLook.Dark.axaml" }
            .SelectMany(file => Load("Theme", file).Descendants())
            .Single(element =>
                element.Attributes().Any(a => a.Name.LocalName == "Key" && a.Value == key)
            );

        // A brush names its color in an attribute; a <Color> holds it as text. Either may point on.
        return Resolve(resource.Attribute("Color")?.Value ?? resource.Value.Trim());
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
            return (value <= 0.04045) switch
            {
                true => value / 12.92,
                false => Math.Pow((value + 0.055) / 1.055, 2.4),
            };
        }

        return 0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);
    }
}
