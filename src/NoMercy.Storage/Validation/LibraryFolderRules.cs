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

using System.Text.RegularExpressions;

namespace NoMercy.Storage.Validation;

public readonly record struct LibraryFolderVerdict(bool Allowed, string? Reason)
{
    public static LibraryFolderVerdict Ok { get; } = new(true, null);
}

/// <summary>
/// Decides whether a local path may be a library folder. A library folder is watched
/// recursively, so a drive root or a system folder would make the server watch the whole
/// machine. Network and object-store paths (UNC, scheme://) are not judged here.
/// </summary>
public static partial class LibraryFolderRules
{
    private static readonly string[] PosixSystemTrees =
    [
        "/bin",
        "/boot",
        "/dev",
        "/etc",
        "/lib",
        "/lib64",
        "/proc",
        "/sbin",
        "/sys",
        "/usr",
        "/System",
        "/Library",
        "/private",
    ];

    private static readonly string[] PosixExactOnly =
    [
        "/home",
        "/root",
        "/var",
        "/Users",
        "/Applications",
    ];

    public static LibraryFolderVerdict Evaluate(string? path)
    {
        string trimmed = (path ?? string.Empty).Trim();
        if (trimmed.Length == 0 || IsNetworkOrScheme(trimmed))
            return LibraryFolderVerdict.Ok;

        string normalized = trimmed.Replace('\\', '/');
        if (DriveRoot().IsMatch(normalized) || normalized.Trim('/').Length == 0)
            return Refuse(trimmed, "a drive root");

        if (WindowsSystemTree().IsMatch(normalized))
            return Refuse(trimmed, "a system folder");

        if (normalized.StartsWith('/'))
        {
            string posix = normalized.TrimEnd('/');
            if (PosixSystemTrees.Any(tree => IsSameOrUnder(posix, tree, StringComparison.Ordinal)))
                return Refuse(trimmed, "a system folder");
            if (
                PosixExactOnly.Any(exact =>
                    IsSameOrUnder(posix, exact, StringComparison.Ordinal)
                    && posix.Length == exact.Length
                )
            )
                return Refuse(trimmed, "a system or user profile folder");
        }

        string resolved = Resolve(normalized);
        StringComparison comparison = OperatingSystem.IsWindows() switch
        {
            true => StringComparison.OrdinalIgnoreCase,
            false => StringComparison.Ordinal,
        };

        foreach (string tree in EnvironmentTrees())
        {
            if (IsSameOrUnder(resolved, tree, comparison))
                return Refuse(trimmed, "a system folder");
        }

        string profile = Clean(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        if (profile.Length > 0 && string.Equals(resolved, profile, comparison))
            return Refuse(trimmed, "a user profile folder");

        return LibraryFolderVerdict.Ok;
    }

    private static LibraryFolderVerdict Refuse(string path, string kind) =>
        new(
            false,
            $"'{path}' is {kind}. A library folder must be the folder that holds your media, not a drive root or a system folder."
        );

    private static bool IsNetworkOrScheme(string path) =>
        path.StartsWith("\\\\", StringComparison.Ordinal)
        || path.StartsWith("//", StringComparison.Ordinal)
        || path.Contains("://", StringComparison.Ordinal);

    private static string Resolve(string normalized)
    {
        try
        {
            return Clean(Path.GetFullPath(normalized));
        }
        catch (Exception)
        {
            return Clean(normalized);
        }
    }

    private static bool IsSameOrUnder(string path, string root, StringComparison comparison)
    {
        string clean = Clean(root);
        return clean.Length > 0
            && (string.Equals(path, clean, comparison) || path.StartsWith(clean + "/", comparison));
    }

    private static string Clean(string root) => root.Replace('\\', '/').TrimEnd('/');

    private static IEnumerable<string> EnvironmentTrees()
    {
        yield return Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        yield return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    }

    [GeneratedRegex(@"^[A-Za-z]:/*$", RegexOptions.None, matchTimeoutMilliseconds: 1000)]
    private static partial Regex DriveRoot();

    [GeneratedRegex(
        @"^[A-Za-z]:/(Windows|Program Files|Program Files \(x86\)|ProgramData)(/|$)",
        RegexOptions.IgnoreCase,
        matchTimeoutMilliseconds: 1000
    )]
    private static partial Regex WindowsSystemTree();
}
