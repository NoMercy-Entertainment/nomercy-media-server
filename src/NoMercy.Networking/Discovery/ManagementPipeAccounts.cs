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

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using Microsoft.Win32;

namespace NoMercy.Networking.Discovery;

/// <summary>Reads the desktop user from a machine-wide value only administrators can write.</summary>
[SupportedOSPlatform("windows")]
public sealed class RegistryManagementUserSidSource : IManagementUserSidSource
{
    public const string KeyPath = @"SOFTWARE\NoMercy\MediaServer";
    public const string ValueName = "ManagementUserSid";

    public string? ReadManagementUserSid()
    {
        using RegistryKey baseKey = RegistryKey.OpenBaseKey(
            RegistryHive.LocalMachine,
            RegistryView.Registry64
        );
        using RegistryKey? key = baseKey.OpenSubKey(KeyPath);
        return key?.GetValue(ValueName) as string;
    }
}

[SupportedOSPlatform("windows")]
public sealed class WindowsSidKindLookup : ISidKindLookup
{
    private const int SidTypeUser = 1;
    private const int SidTypeGroup = 2;
    private const int SidTypeAlias = 4;
    private const int SidTypeWellKnownGroup = 5;

    public ManagementSidKind KindOf(SecurityIdentifier sid)
    {
        byte[] binary = new byte[sid.BinaryLength];
        sid.GetBinaryForm(binary, 0);
        char[] name = new char[256];
        char[] domain = new char[256];
        uint nameLength = (uint)name.Length;
        uint domainLength = (uint)domain.Length;

        if (
            !LookupAccountSidW(
                null,
                binary,
                name,
                ref nameLength,
                domain,
                ref domainLength,
                out int use
            )
        )
            return ManagementSidKind.Unknown;

        return use switch
        {
            SidTypeUser => ManagementSidKind.User,
            SidTypeGroup or SidTypeAlias or SidTypeWellKnownGroup => ManagementSidKind.Group,
            _ => ManagementSidKind.Unknown,
        };
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool LookupAccountSidW(
        string? systemName,
        byte[] sid,
        [Out] char[] name,
        ref uint nameLength,
        [Out] char[] domainName,
        ref uint domainLength,
        out int use
    );
}

/// <summary>Who may own the management pipe a client is about to trust.</summary>
[SupportedOSPlatform("windows")]
public static class ManagementPipeOwners
{
    public const string ServiceName = "NoMercyMediaServer";

    private static readonly SecurityIdentifier LocalSystem = new(
        WellKnownSidType.LocalSystemSid,
        domainSid: null
    );

    private static readonly SecurityIdentifier Administrators = new(
        WellKnownSidType.BuiltinAdministratorsSid,
        domainSid: null
    );

    public static bool IsTrusted(
        SecurityIdentifier? owner,
        IReadOnlyCollection<SecurityIdentifier> serviceAccounts
    )
    {
        if (owner is null)
            return false;

        return owner == WindowsIdentity.GetCurrent().User
            || owner == LocalSystem
            || owner == Administrators
            || serviceAccounts.Contains(owner);
    }

    public static bool IsTrustedForThisMachine(SecurityIdentifier? owner) =>
        IsTrusted(owner, InstalledServiceAccounts());

    /// <summary>The account the installed server service runs as, from the service's own key.</summary>
    public static IReadOnlyCollection<SecurityIdentifier> InstalledServiceAccounts()
    {
        try
        {
            using RegistryKey baseKey = RegistryKey.OpenBaseKey(
                RegistryHive.LocalMachine,
                RegistryView.Registry64
            );
            using RegistryKey? key = baseKey.OpenSubKey(
                $@"SYSTEM\CurrentControlSet\Services\{ServiceName}"
            );
            if (key?.GetValue("ObjectName") is not string account || account.Length == 0)
                return [];

            if (string.Equals(account, "LocalSystem", StringComparison.OrdinalIgnoreCase))
                return [LocalSystem];

            return
            [
                (SecurityIdentifier)new NTAccount(account).Translate(typeof(SecurityIdentifier)),
            ];
        }
        catch (SystemException)
        {
            return [];
        }
    }
}
