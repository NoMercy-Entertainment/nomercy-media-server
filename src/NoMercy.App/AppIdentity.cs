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

/// <summary>The user agent the desktop app sends, so the web app and the server know it is NoMercy App.</summary>
public static class AppIdentity
{
    public const string Token = "NoMercyApp";

    // WebView2's own agent, rebuilt from the runtime version because SetUserAgent replaces it whole.
    public static string? UserAgent(bool isWindows, string? webView2Version, string appVersion)
    {
        if (!isWindows || string.IsNullOrWhiteSpace(webView2Version))
            return null;

        string major = webView2Version.Split('.')[0];
        return $"Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/{major}.0.0.0 Safari/537.36 Edg/{major}.0.0.0 {Token}/{appVersion}";
    }
}
