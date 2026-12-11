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
using Microsoft.Win32;

namespace NoMercy.App;

public static class WebView2Runtime
{
    public const string DownloadUrl = "https://developer.microsoft.com/microsoft-edge/webview2/";

    private const string ClientKey = "{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";

    private static readonly string[] SubKeys =
    [
        @"SOFTWARE\WOW6432Node\Microsoft\EdgeUpdate\Clients\" + ClientKey,
        @"SOFTWARE\Microsoft\EdgeUpdate\Clients\" + ClientKey,
    ];

    // Microsoft's documented check: the "pv" value of the runtime's EdgeUpdate client, per machine or per user.
    public static string? FindVersion(Func<string, string, string?> readPv)
    {
        foreach (string hive in new[] { "HKLM", "HKCU" })
        foreach (string subKey in SubKeys)
        {
            string? pv = readPv(hive, subKey);
            if (!string.IsNullOrWhiteSpace(pv) && pv != "0.0.0.0")
                return pv;
        }

        return null;
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static string? FindInstalledVersion() =>
        FindVersion(
            (hive, subKey) =>
            {
                using RegistryKey? key = (
                    hive switch
                    {
                        "HKLM" => Registry.LocalMachine,
                        _ => Registry.CurrentUser,
                    }
                ).OpenSubKey(subKey);
                return key?.GetValue("pv") as string;
            }
        );

    public static string BuildFailureMessage(string reason) =>
        $"NoMercy App cannot start.\n\n{reason}\n\nInstall the Microsoft Edge WebView2 Runtime from:\n{DownloadUrl}\n\nOpen this page now?";

    public static string LogPath { get; } =
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NoMercy",
            "logs",
            "app-startup.log"
        );

    public static void Log(string text)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
            File.AppendAllText(LogPath, $"{DateTime.UtcNow:O} {text}{Environment.NewLine}");
        }
        catch
        { /* the log is best effort; the message box already told the user */
        }
    }

    // Writes the reason to the log, shows a native message box and offers the download page.
    public static void ReportFailure(string reason)
    {
        Log(reason);
        if (!OperatingSystem.IsWindows())
        {
            Console.Error.WriteLine(reason);
            return;
        }

        const uint MbYesNo = 0x4;
        const uint MbIconError = 0x10;
        const int IdYes = 6;
        int answer = MessageBoxW(
            IntPtr.Zero,
            BuildFailureMessage(reason),
            "NoMercy App",
            MbYesNo | MbIconError
        );
        if (answer == IdYes)
            Process.Start(new ProcessStartInfo(DownloadUrl) { UseShellExecute = true })?.Dispose();
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr hWnd, string text, string caption, uint type);
}
