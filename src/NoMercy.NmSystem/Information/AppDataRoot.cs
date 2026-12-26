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

using System.Security.AccessControl;
using System.Security.Principal;

namespace NoMercy.NmSystem.Information;

/// <summary>
/// Chooses the base folder that holds the NoMercy data folder on Windows.
/// A server running as the LocalSystem service keeps its data in ProgramData, where
/// users can reach it. A server running as a normal user keeps %LOCALAPPDATA%.
/// </summary>
public static class AppDataRoot
{
    // Replaced by tests, which cannot run as LocalSystem.
    internal static Func<bool> IsLocalSystemAccount { get; set; } = DetectLocalSystem;

    private static bool DetectLocalSystem()
    {
        return OperatingSystem.IsWindows() && WindowsIdentity.GetCurrent().IsSystem;
    }

    internal static string ResolveBase(
        bool isLocalSystem,
        string localAppData,
        string commonAppData
    )
    {
        return isLocalSystem switch
        {
            true => commonAppData,
            false => localAppData,
        };
    }

    internal static bool HasData(string root)
    {
        return File.Exists(Path.Combine(root, "data", "media.db"))
            || File.Exists(Path.Combine(root, "data", "app.db"));
    }

    /// <summary>True when a server once ran in this user's own name and left its databases.</summary>
    public static bool UserHasOwnData()
    {
        return HasData(
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "NoMercy"
            )
        );
    }

    /// <summary>
    /// A normal user process (the launcher, the CLI) follows a service install: when the
    /// service root has data and the user's own root has none, use the service root.
    /// </summary>
    internal static string ResolveUserRoot(string localRoot, string commonRoot)
    {
        return (HasData(commonRoot) && !HasData(localRoot)) switch
        {
            true => commonRoot,
            false => localRoot,
        };
    }

    /// <summary>
    /// ProgramData lets every local user read what a service creates. The key ring,
    /// the secrets and the certificate keys must stay readable by SYSTEM and
    /// Administrators only, so a user cannot decrypt app.db.
    /// </summary>
    internal static void RestrictToAdministrators(string directory)
    {
        if (!OperatingSystem.IsWindows() || !Directory.Exists(directory))
            return;

        DirectoryInfo info = new(directory);
        DirectorySecurity security = new();
        security.SetAccessRuleProtection(true, false);
        foreach (
            WellKnownSidType sidType in new[]
            {
                WellKnownSidType.LocalSystemSid,
                WellKnownSidType.BuiltinAdministratorsSid,
            }
        )
        {
            security.AddAccessRule(
                new(
                    new SecurityIdentifier(sidType, null),
                    FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                    PropagationFlags.None,
                    AccessControlType.Allow
                )
            );
        }
        info.SetAccessControl(security);
    }
}
