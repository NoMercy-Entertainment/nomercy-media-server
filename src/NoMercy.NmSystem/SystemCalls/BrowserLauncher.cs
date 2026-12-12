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

using System.Diagnostics;
using System.Runtime.InteropServices;

namespace NoMercy.NmSystem.SystemCalls;

/// <summary>
/// The one place that opens a URL in the user's default browser. Every code path that
/// shows a web page goes through <see cref="Open(string)"/>, so setting
/// <see cref="DisabledVariable"/> to <see cref="DisabledValue"/> keeps a whole process
/// from opening a tab. Every test assembly sets it before any test runs.
/// </summary>
public static class BrowserLauncher
{
    public const string DisabledVariable = "NOMERCY_NO_BROWSER";

    public const string DisabledValue = "1";

    public static void Open(string url) =>
        Open(url, Environment.GetEnvironmentVariable, StartProcess);

    public static void Open(
        string url,
        Func<string, string?> getEnvironmentVariable,
        Action<ProcessStartInfo> startProcess
    )
    {
        if (getEnvironmentVariable(DisabledVariable) == DisabledValue)
            return;

        startProcess(CreateStartInfo(url));
    }

    private static ProcessStartInfo CreateStartInfo(string url)
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            return new(url) { UseShellExecute = true };

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            return new("xdg-open", url);

        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            return new("open", url);

        throw new PlatformNotSupportedException("Unsupported OS for browser launch");
    }

    private static void StartProcess(ProcessStartInfo startInfo) =>
        Process.Start(startInfo)?.Dispose();
}
