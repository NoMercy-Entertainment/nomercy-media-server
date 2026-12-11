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

using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.AspNetCore.Server.Kestrel.Transport.NamedPipes;

namespace NoMercy.Networking.Discovery;

[SupportedOSPlatform("windows")]
public interface IManagementUserSidSource
{
    string? ReadManagementUserSid();
}

public enum ManagementSidKind
{
    Unknown,
    User,
    Group,
}

[SupportedOSPlatform("windows")]
public interface ISidKindLookup
{
    ManagementSidKind KindOf(SecurityIdentifier sid);
}

/// <summary>
/// The access list of the management pipe on Windows: the server's own account,
/// SYSTEM and Administrators in full, one configured desktop user to read and write.
/// </summary>
[SupportedOSPlatform("windows")]
public static class ManagementPipeSecurity
{
    private static readonly SecurityIdentifier LocalSystem = new(
        WellKnownSidType.LocalSystemSid,
        domainSid: null
    );

    private static readonly SecurityIdentifier Administrators = new(
        WellKnownSidType.BuiltinAdministratorsSid,
        domainSid: null
    );

    private static readonly SecurityIdentifier Network = new(
        WellKnownSidType.NetworkSid,
        domainSid: null
    );

    public static void ConfigureTransport(
        NamedPipeTransportOptions options,
        IManagementUserSidSource source,
        ISidKindLookup lookup,
        Action<string> log
    )
    {
        SecurityIdentifier serverAccount =
            WindowsIdentity.GetCurrent().User
            ?? throw new InvalidOperationException("The server process has no user account.");

        options.CurrentUserOnly = false;
        options.PipeSecurity = Create(serverAccount, ResolveOwnerUser(source, lookup, log));
    }

    public static PipeSecurity Create(
        SecurityIdentifier serverAccount,
        SecurityIdentifier? ownerUser
    )
    {
        PipeSecurity security = new();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.AddAccessRule(
            new(serverAccount, PipeAccessRights.FullControl, AccessControlType.Allow)
        );
        security.AddAccessRule(
            new(LocalSystem, PipeAccessRights.FullControl, AccessControlType.Allow)
        );
        security.AddAccessRule(
            new(Administrators, PipeAccessRights.FullControl, AccessControlType.Allow)
        );
        if (ownerUser is not null)
            security.AddAccessRule(
                new(ownerUser, PipeAccessRights.ReadWrite, AccessControlType.Allow)
            );
        security.AddAccessRule(new(Network, PipeAccessRights.FullControl, AccessControlType.Deny));
        return security;
    }

    public static SecurityIdentifier? ResolveOwnerUser(
        IManagementUserSidSource source,
        ISidKindLookup lookup,
        Action<string> log
    )
    {
        string? raw = source.ReadManagementUserSid();
        if (string.IsNullOrWhiteSpace(raw))
        {
            log(
                "Management pipe: no desktop user is configured; only this account, SYSTEM and Administrators can connect."
            );
            return null;
        }

        SecurityIdentifier sid;
        try
        {
            sid = new(raw.Trim());
        }
        catch (ArgumentException)
        {
            log("Management pipe: the configured desktop user is not a valid SID and is ignored.");
            return null;
        }

        ManagementSidKind kind = lookup.KindOf(sid);
        if (kind == ManagementSidKind.User)
            return sid;

        log(
            kind switch
            {
                ManagementSidKind.Group =>
                    $"Management pipe: the configured desktop user {sid.Value} is a group and is ignored.",
                _ =>
                    $"Management pipe: the configured desktop user {sid.Value} is not a known user account and is ignored.",
            }
        );
        return null;
    }
}
