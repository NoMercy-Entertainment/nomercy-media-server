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

    /// <summary>The engine's own agent (WebView2, WebKitGTK or WKWebView) with the app token; null when nothing changes.</summary>
    public static string? WithToken(string? engineAgent, string appVersion)
    {
        if (string.IsNullOrWhiteSpace(engineAgent) || engineAgent.Contains($"{Token}/", StringComparison.Ordinal))
            return null;

        return $"{engineAgent} {Token}/{appVersion}";
    }
}
