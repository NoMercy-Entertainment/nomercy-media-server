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

namespace NoMercy.Launcher.Models;

/// <summary>The launcher's look: follow the system, or always light, or always dark.</summary>
public enum ColorScheme
{
    System,
    Light,
    Dark,
}

public static class ColorSchemeExtensions
{
    public static ColorScheme Next(this ColorScheme scheme) =>
        scheme switch
        {
            ColorScheme.System => ColorScheme.Light,
            ColorScheme.Light => ColorScheme.Dark,
            _ => ColorScheme.System,
        };

    public static ThemeVariant Variant(this ColorScheme scheme) =>
        scheme switch
        {
            ColorScheme.Light => ThemeVariant.Light,
            ColorScheme.Dark => ThemeVariant.Dark,
            _ => ThemeVariant.Default,
        };

    /// <summary>The Moooom icon that shows the current choice.</summary>
    public static string Icon(this ColorScheme scheme) =>
        scheme switch
        {
            ColorScheme.Light => "brightnessSunny",
            ColorScheme.Dark => "moon",
            _ => "contrast",
        };
}
