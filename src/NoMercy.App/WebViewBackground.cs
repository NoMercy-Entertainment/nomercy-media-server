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

namespace NoMercy.App;

/// <summary>
/// The color WebView2 paints before the first page: the same black as the web
/// app's splash, so the window never flashes white or gray while it opens or resizes.
/// </summary>
public static class WebViewBackground
{
    public const string EnvironmentVariable = "WEBVIEW2_DEFAULT_BACKGROUND_COLOR";

    public const string DefaultColor = "FF000000";

    /// <summary>The native window's own color: it paints before WebView2 exists, so it must be the same black.</summary>
    public const string HostWindowColor = "#000000";

    public static string? Resolve(bool isWindows, string? existing)
    {
        if (!isWindows || !string.IsNullOrEmpty(existing))
            return null;

        return DefaultColor;
    }
}
