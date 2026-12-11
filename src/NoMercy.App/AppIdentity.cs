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

public enum AppPlatform
{
    Windows,
    MacOs,
    Linux,
}

/// <summary>The user agent the desktop app sends, so the web app and the server know it is NoMercy App.</summary>
public static class AppIdentity
{
    public const string Token = "NoMercyApp";

    /// <summary>The web engine's agent (WebView2, WKWebView, WebKitGTK); InfiniFrame replaces it and cannot read it back.</summary>
    public static string EngineAgent(AppPlatform platform, string? webView2Version) =>
        platform switch
        {
            AppPlatform.MacOs =>
                "Mozilla/5.0 (Macintosh; Intel Mac OS X 10_15_7) AppleWebKit/605.1.15 (KHTML, like Gecko)",
            AppPlatform.Linux =>
                "Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/605.1.15 (KHTML, like Gecko)",
            _ => EdgeAgent(webView2Version),
        };

    public static AppPlatform CurrentPlatform =>
        true switch
        {
            _ when OperatingSystem.IsWindows() => AppPlatform.Windows,
            _ when OperatingSystem.IsMacOS() => AppPlatform.MacOs,
            _ => AppPlatform.Linux,
        };

    // Chromium reports only the major version: "<major>.0.0.0".
    private static string EdgeAgent(string? webView2Version)
    {
        string major = true switch
        {
            _ when webView2Version?.Split('.')[0] is { Length: > 0 } m && m.All(char.IsDigit) => m,
            _ => "120",
        };
        string reduced = $"{major}.0.0.0";
        return $"Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/{reduced} Safari/537.36 Edg/{reduced}";
    }

    /// <summary>The engine's own agent (WebView2, WebKitGTK or WKWebView) with the app token; null when nothing changes.</summary>
    public static string? WithToken(string? engineAgent, string appVersion)
    {
        if (
            string.IsNullOrWhiteSpace(engineAgent)
            || engineAgent.Contains($"{Token}/", StringComparison.Ordinal)
        )
            return null;

        return $"{engineAgent} {Token}/{appVersion}";
    }
}
