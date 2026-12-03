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

using Avalonia;

namespace NoMercy.Launcher.Views;

/// <summary>Decides whether the window place the user saved is still usable.</summary>
internal static class WindowPlacement
{
    /// <summary>How many pixels of the title area must lie on a screen for the place to count.</summary>
    internal const int MinimumVisiblePixels = 120;

    internal static PixelPoint? Restore(
        int? x,
        int? y,
        int width,
        int height,
        IReadOnlyList<PixelRect> screens
    )
    {
        if (x is null || y is null)
            return null;

        PixelRect window = new(x.Value, y.Value, width, height);
        foreach (PixelRect screen in screens)
        {
            PixelRect shown = screen.Intersect(window);
            if (shown.Width >= MinimumVisiblePixels && shown.Height >= MinimumVisiblePixels)
                return new PixelPoint(x.Value, y.Value);
        }

        return null;
    }
}
