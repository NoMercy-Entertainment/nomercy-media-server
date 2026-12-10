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

using Avalonia.Data.Converters;
using Avalonia.Media;

namespace NoMercy.Launcher.ViewModels;

/// <summary>Sets a row's level style class; the colors are in the log view's styles.</summary>
public static class LevelIsConverter
{
    public static FuncValueConverter<string, string, bool> Instance { get; } =
        new((level, name) => string.Equals(level, name, StringComparison.OrdinalIgnoreCase));
}

public static class LevelWeightConverter
{
    public static FuncValueConverter<string, FontWeight> Instance { get; } =
        new(level =>
            level?.ToLowerInvariant() switch
            {
                "fatal" => FontWeight.Bold,
                "error" => FontWeight.Bold,
                _ => FontWeight.Normal,
            }
        );
}

public static class LogColorConverter
{
    private static readonly SolidColorBrush DefaultBrush = new(Color.Parse("#D1D5DB"));

    // The lightest tint a log row gets (selected and hovered).
    private static readonly Color TintedRow = Color.Parse("#454545");

    private const double MinimumContrast = 4.5;

    private static double Contrast(Color first, Color second)
    {
        double a = Luminance(first);
        double b = Luminance(second);

        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static double Luminance(Color color) =>
        (0.2126 * Linear(color.R)) + (0.7152 * Linear(color.G)) + (0.0722 * Linear(color.B));

    private static double Linear(byte channel)
    {
        double value = channel / 255.0;

        return (value <= 0.04045) switch
        {
            true => value / 12.92,
            false => Math.Pow((value + 0.055) / 1.055, 2.4),
        };
    }

    public static FuncValueConverter<string, IBrush> Instance { get; } =
        new(colorHex =>
        {
            if (string.IsNullOrEmpty(colorHex))
                return DefaultBrush;

            try
            {
                Color color = Color.Parse(colorHex);

                return (Contrast(color, TintedRow) < MinimumContrast) switch
                {
                    true => DefaultBrush,
                    false => new SolidColorBrush(color),
                };
            }
            catch
            {
                return DefaultBrush;
            }
        });
}
