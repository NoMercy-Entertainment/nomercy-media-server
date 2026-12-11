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

/// <summary>The rail, the title buttons and the boot dialog keep the Launcher's own look.</summary>
public sealed class ChromeLookTests
{
    private static XDocument Load(string folder, string file) =>
        XDocument.Load(RepoPaths.At("src", "NoMercy.Launcher", folder, file));

    private static string Setter(string selector, string property) =>
        Load("Styles", "LauncherStyles.axaml")
            .Descendants()
            .Single(e => e.Attribute("Selector")?.Value == selector)
            .Elements()
            .Single(s => s.Attribute("Property")?.Value == property)
            .Attribute("Value")!
            .Value;

    private static Color Token(string key)
    {
        XElement element = new[] { "NmTokens.Dark.axaml", "LauncherLook.Dark.axaml" }
            .SelectMany(file => Load("Theme", file).Descendants())
            .Single(e => e.Attributes().Any(a => a.Name.LocalName == "Key" && a.Value == key));
        string value = element.Attribute("Color")?.Value ?? element.Value.Trim();
        return value.StartsWith("{DynamicResource ", StringComparison.Ordinal) switch
        {
            true => Token(value["{DynamicResource ".Length..^1]),
            false => Color.Parse(value),
        };
    }

    [Fact]
    public void DarkScrim_IsThirtyPercentBlack()
    {
        Color scrim = Token("Launcher-Scrim-Brush");

        Assert.Equal(Color.Parse("#4D000000"), scrim);
    }

    private static Color Named(string setterValue) =>
        setterValue switch
        {
            "{DynamicResource Nm-Text-Secondary-Brush}" => Token("Nm-Slate-11"),
            _ => Token(setterValue["{DynamicResource ".Length..^1]),
        };

    private static double Luminance(Color c)
    {
        static double Lin(byte v) =>
            (v / 255.0 <= 0.04045) switch
            {
                true => v / 255.0 / 12.92,
                false => Math.Pow((v / 255.0 + 0.055) / 1.055, 2.4),
            };

        return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
    }

    private static double Contrast(Color a, Color b) =>
        (Math.Max(Luminance(a), Luminance(b)) + 0.05)
        / (Math.Min(Luminance(a), Luminance(b)) + 0.05);

    [Fact]
    public void RailText_ContrastsWithTheSurface_AtOrAbove4Point5()
    {
        Color text = Named(Setter("ListBox.rail > ListBoxItem", "Foreground"));

        Contrast(text, Token("Launcher-Surface-Brush")).Should().BeGreaterThanOrEqualTo(4.5);
    }

    [Fact]
    public void TitleButtonIcon_ContrastsWithTheSurface_AtOrAbove3()
    {
        Color icon = Named(Setter("Button.close icons|MoooomIcon", "Stroke"));

        Contrast(icon, Token("Launcher-Surface-Brush")).Should().BeGreaterThanOrEqualTo(3.0);
    }

    [Fact]
    public void BootDialogCard_UsesTheLauncherSurfaceAndRing()
    {
        string view = File.ReadAllText(
            RepoPaths.At("src", "NoMercy.Launcher", "Views", "BootDialogView.axaml")
        );

        view.Should().Contain("Background=\"{DynamicResource Launcher-Surface-Glow-Brush}\"");
        view.Should().Contain("BorderBrush=\"{DynamicResource Launcher-Ring-Brush}\"");
    }
}
