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

using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using NoMercy.NmSystem.Information;

namespace NoMercy.NmSystem.SystemCalls;

/// <summary>
/// Finds a running media server that belongs to this installation. It only looks; it never
/// ends a process.
/// </summary>
public static class OwnServerProcess
{
    private const string ProcessName = "NoMercyMediaServer";

    public static string?[] InstallFolders() =>
        [
            Path.GetDirectoryName(
                Environment.ProcessPath ?? Assembly.GetExecutingAssembly().Location
            ),
            Environment.GetEnvironmentVariable("NOMERCY_INSTALL_DIR"),
            AppFiles.BinariesPath,
        ];

    public static bool Exists(IEnumerable<string?> folders)
    {
        List<string> ownFolders = folders
            .OfType<string>()
            .Where(folder => folder.Length > 0)
            .ToList();
        bool exists = false;
        foreach (Process process in Process.GetProcessesByName(ProcessName))
        {
            using (process)
                exists |= IsOwnExecutable(TryGetExecutablePath(process), ownFolders);
        }

        return exists;
    }

    // A path that cannot be read counts as ours, so nothing is swapped under a live server.
    public static bool IsOwnExecutable(string? executablePath, IReadOnlyList<string> ownFolders)
    {
        if (string.IsNullOrEmpty(executablePath))
            return true;

        string fullPath = Path.GetFullPath(executablePath);
        return ownFolders.Any(folder =>
            fullPath.StartsWith(
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder))
                    + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase
            )
        );
    }

    private static string? TryGetExecutablePath(Process process)
    {
        try
        {
            return process.MainModule?.FileName;
        }
        catch (Exception ex)
            when (ex is Win32Exception or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }
}
