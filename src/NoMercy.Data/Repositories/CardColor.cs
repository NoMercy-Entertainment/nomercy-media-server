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

using System.Globalization;
using System.Text.RegularExpressions;
using NoMercy.Database;

namespace NoMercy.Data.Repositories;

/// <summary>
/// The one color a card takes from a palette, as the apps pick it (pickPaletteHex). Picking it
/// here keeps a page of ~1600 posters from carrying six colors each.</summary>
public static partial class CardColor
{
    private const int TooDark = 40;
    private const int TooLight = 120;
    private const double InkLightness = 0.08;
    private const double PaperLightness = 0.90;

    [GeneratedRegex(@"\d+", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Number();

    public static string? Pick(PaletteColors? palette)
    {
        if (palette is null)
            return null;

        string?[] candidates =
        [
            palette.Dominant,
            palette.Primary,
            palette.DarkVibrant,
            palette.LightVibrant,
            palette.DarkMuted,
            palette.LightMuted,
        ];

        return candidates.Select(Usable).FirstOrDefault(color => color is not null);
    }

    private static string? Usable(string? color)
    {
        if (Channels(color) is not { } channels || IsInkOrPaper(channels))
            return null;

        return Brightness(channels) switch
        {
            <= TooDark => AtBrightness(channels, TooDark + 1),
            >= TooLight => AtBrightness(channels, TooLight - 1),
            _ => color,
        };
    }

    private static bool IsInkOrPaper((int R, int G, int B) color)
    {
        int highest = Math.Max(color.R, Math.Max(color.G, color.B));
        int lowest = Math.Min(color.R, Math.Min(color.G, color.B));
        double lightness = (highest + lowest) / 510.0;
        return lightness is <= InkLightness or >= PaperLightness;
    }

    // Rounded down as in the apps, so an edge value gives the same color everywhere.
    private static int Brightness((int R, int G, int B) color) =>
        (int)Math.Floor(0.2126 * color.R + 0.7152 * color.G + 0.0722 * color.B);

    private static string AtBrightness((int R, int G, int B) color, int target)
    {
        double factor = (double)target / Math.Max(1, Brightness(color));
        return $"#{Scaled(color.R, factor):X2}{Scaled(color.G, factor):X2}{Scaled(color.B, factor):X2}";
    }

    private static int Scaled(int channel, double factor) =>
        Math.Min(255, (int)Math.Floor(channel * factor + 0.5));

    private static (int R, int G, int B)? Channels(string? color)
    {
        if (string.IsNullOrEmpty(color))
            return null;

        if (color[0] == '#')
            return HexChannels(color);

        // Early server versions stored a color as rgb(80 90 100).
        MatchCollection numbers = Number().Matches(color);
        if (numbers.Count < 3)
            return null;

        return (Channel(numbers[0]), Channel(numbers[1]), Channel(numbers[2]));
    }

    private static int Channel(Match number) =>
        int.Parse(number.Value, CultureInfo.InvariantCulture);

    private static (int R, int G, int B)? HexChannels(string color)
    {
        string hex = color.Length switch
        {
            4 => $"{color[1]}{color[1]}{color[2]}{color[2]}{color[3]}{color[3]}",
            _ => color.Substring(1, Math.Min(6, color.Length - 1)),
        };
        if (
            !int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int packed)
        )
            return null;

        return ((packed >> 16) & 0xFF, (packed >> 8) & 0xFF, packed & 0xFF);
    }
}
