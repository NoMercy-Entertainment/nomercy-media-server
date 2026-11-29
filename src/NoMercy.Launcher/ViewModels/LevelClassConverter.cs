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

    public static FuncValueConverter<string, IBrush> Instance { get; } =
        new(colorHex =>
        {
            if (string.IsNullOrEmpty(colorHex))
                return DefaultBrush;

            try
            {
                return new SolidColorBrush(Color.Parse(colorHex));
            }
            catch
            {
                return DefaultBrush;
            }
        });
}
