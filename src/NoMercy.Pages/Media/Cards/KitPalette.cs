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

using KitColorPalette = NoMercy.Kit.ColorPalette;
using KitPaletteColors = NoMercy.Kit.PaletteColors;
using StoredColorPalette = NoMercy.Database.ColorPalette;
using StoredPaletteColors = NoMercy.Database.PaletteColors;

namespace NoMercy.Pages.Media.Cards;

/// <summary>The stored colors of a title's pictures, in the kit's palette types.</summary>
public static class KitPalette
{
    /// <summary>The palette of a row as the store keeps it, a JSON text; null when it has none.</summary>
    public static KitColorPalette? OfStored(string? palette) =>
        StoredColorPalette.FromJsonOrNull(palette) switch
        {
            null => null,
            { } stored => Of(stored),
        };

    public static KitColorPalette Of(StoredColorPalette palette) =>
        new()
        {
            Poster = Of(palette.Poster),
            Backdrop = Of(palette.Backdrop),
            Still = Of(palette.Still),
            Profile = Of(palette.Profile),
            Image = Of(palette.Image),
            Cover = Of(palette.Cover),
        };

    public static KitPaletteColors? Of(StoredPaletteColors? colors) =>
        colors switch
        {
            null => null,
            _ => new()
            {
                DarkVibrant = colors.DarkVibrant,
                Primary = colors.Primary,
                Dominant = colors.Dominant,
                LightVibrant = colors.LightVibrant,
                DarkMuted = colors.DarkMuted,
                LightMuted = colors.LightMuted,
            },
        };
}
