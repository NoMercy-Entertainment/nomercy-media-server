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
using NoMercy.Networking.Discovery;
using Xunit;

namespace NoMercy.Tests.Networking;

[Trait("Category", "Unit")]
[SupportedOSPlatform("windows")]
public sealed class ManagementPipeSecurityTests
{
    private const string ServerSid = "S-1-5-21-1000000001-1000000002-1000000003-1101";
    private const string OwnerUserSid = "S-1-5-21-1000000001-1000000002-1000000003-1102";
    private const string GroupSid = "S-1-5-21-1000000001-1000000002-1000000003-1103";

    private static readonly string[] BroadGroups =
    [
        "S-1-1-0",
        "S-1-5-32-545",
        "S-1-5-11",
        "S-1-5-4",
    ];

    private sealed class FixedSidSource(string? value) : IManagementUserSidSource
    {
        public string? ReadManagementUserSid() => value;
    }

    private sealed class FakeKindLookup(Dictionary<string, ManagementSidKind> kinds)
        : ISidKindLookup
    {
        public ManagementSidKind KindOf(SecurityIdentifier sid) =>
            kinds.TryGetValue(sid.Value, out ManagementSidKind kind) switch
            {
                true => kind,
                false => ManagementSidKind.Unknown,
            };
    }

    private static FakeKindLookup MadeUpAccounts() =>
        new(
            new() { [OwnerUserSid] = ManagementSidKind.User, [GroupSid] = ManagementSidKind.Group }
        );

    private static List<(string Sid, AccessControlType Type, PipeAccessRights Rights)> RulesOf(
        PipeSecurity security
    )
    {
        List<(string, AccessControlType, PipeAccessRights)> rules = [];
        foreach (
            PipeAccessRule rule in security.GetAccessRules(
                includeExplicit: true,
                includeInherited: true,
                targetType: typeof(SecurityIdentifier)
            )
        )
            rules.Add(
                (rule.IdentityReference.Value, rule.AccessControlType, rule.PipeAccessRights)
            );
        return rules;
    }

    [SkippableFact]
    public void Create_WithOwnerUser_HoldsExactlyTheFiveExpectedEntries()
    {
        Skip.IfNot(OperatingSystem.IsWindows());

        PipeSecurity security = ManagementPipeSecurity.Create(
            new(ServerSid),
            new SecurityIdentifier(OwnerUserSid)
        );

        RulesOf(security)
            .Should()
            .BeEquivalentTo(
                new List<(string, AccessControlType, PipeAccessRights)>
                {
                    (ServerSid, AccessControlType.Allow, PipeAccessRights.FullControl),
                    ("S-1-5-18", AccessControlType.Allow, PipeAccessRights.FullControl),
                    ("S-1-5-32-544", AccessControlType.Allow, PipeAccessRights.FullControl),
                    (
                        OwnerUserSid,
                        AccessControlType.Allow,
                        PipeAccessRights.ReadWrite | PipeAccessRights.Synchronize
                    ),
                    ("S-1-5-2", AccessControlType.Deny, PipeAccessRights.FullControl),
                }
            );
    }

    [SkippableFact]
    public void Create_OwnerUserRights_ExcludeNewInstancesAndAclChanges()
    {
        Skip.IfNot(OperatingSystem.IsWindows());

        PipeSecurity security = ManagementPipeSecurity.Create(
            new(ServerSid),
            new SecurityIdentifier(OwnerUserSid)
        );

        PipeAccessRights ownerRights = RulesOf(security).Single(r => r.Sid == OwnerUserSid).Rights;
        PipeAccessRights forbidden =
            PipeAccessRights.CreateNewInstance
            | PipeAccessRights.ChangePermissions
            | PipeAccessRights.TakeOwnership;
        (ownerRights & forbidden).Should().Be((PipeAccessRights)0);
    }

    [SkippableFact]
    public void Create_WithoutOwnerUser_GrantsNoBroadGroup()
    {
        Skip.IfNot(OperatingSystem.IsWindows());

        PipeSecurity security = ManagementPipeSecurity.Create(new(ServerSid), ownerUser: null);

        List<string> sids = RulesOf(security).Select(r => r.Sid).ToList();
        sids.Should().NotContain(BroadGroups);
        sids.Should().HaveCount(4);
    }

    [SkippableTheory]
    [InlineData("S-1-1-0")]
    [InlineData("S-1-5-32-545")]
    [InlineData("S-1-5-11")]
    [InlineData("S-1-5-4")]
    public void ResolveOwnerUser_BroadGroupSid_IsIgnoredByTheRealLookup(string configured)
    {
        Skip.IfNot(OperatingSystem.IsWindows());
        List<string> log = [];

        SecurityIdentifier? owner = ManagementPipeSecurity.ResolveOwnerUser(
            new FixedSidSource(configured),
            new WindowsSidKindLookup(),
            log.Add
        );

        owner.Should().BeNull();
        log.Should().HaveCount(1);
    }

    [SkippableFact]
    public void ResolveOwnerUser_MadeUpGroupSid_IsIgnoredAndLoggedOnce()
    {
        Skip.IfNot(OperatingSystem.IsWindows());
        List<string> log = [];

        SecurityIdentifier? owner = ManagementPipeSecurity.ResolveOwnerUser(
            new FixedSidSource(GroupSid),
            MadeUpAccounts(),
            log.Add
        );

        owner.Should().BeNull();
        log.Should().HaveCount(1);
    }

    [SkippableTheory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-sid")]
    [InlineData("S-1-5-21-1000000001-1000000002-1000000003-1199")]
    public void ResolveOwnerUser_MissingInvalidOrUnknownSid_IsIgnoredAndLoggedOnce(
        string? configured
    )
    {
        Skip.IfNot(OperatingSystem.IsWindows());
        List<string> log = [];

        SecurityIdentifier? owner = ManagementPipeSecurity.ResolveOwnerUser(
            new FixedSidSource(configured),
            MadeUpAccounts(),
            log.Add
        );

        owner.Should().BeNull();
        log.Should().HaveCount(1);
    }

    [SkippableFact]
    public void ResolveOwnerUser_UserSid_IsReturnedWithoutALogLine()
    {
        Skip.IfNot(OperatingSystem.IsWindows());
        List<string> log = [];

        SecurityIdentifier? owner = ManagementPipeSecurity.ResolveOwnerUser(
            new FixedSidSource(OwnerUserSid),
            MadeUpAccounts(),
            log.Add
        );

        owner.Should().Be(new SecurityIdentifier(OwnerUserSid));
        log.Should().BeEmpty();
    }

    [SkippableFact]
    public void WindowsSidKindLookup_CurrentUser_IsAUser()
    {
        Skip.IfNot(OperatingSystem.IsWindows());

        ManagementSidKind kind = new WindowsSidKindLookup().KindOf(
            WindowsIdentity.GetCurrent().User!
        );

        kind.Should().Be(ManagementSidKind.User);
    }

    [SkippableFact]
    public void ConfigureTransport_TurnsOffCurrentUserOnlyAndSetsTheAcl()
    {
        Skip.IfNot(OperatingSystem.IsWindows());
        NamedPipeTransportOptions options = new();

        ManagementPipeSecurity.ConfigureTransport(
            options,
            new FixedSidSource(OwnerUserSid),
            MadeUpAccounts(),
            _ => { }
        );

        options.CurrentUserOnly.Should().BeFalse();
        List<string> sids = RulesOf(options.PipeSecurity!).Select(r => r.Sid).ToList();
        sids.Should().Contain(WindowsIdentity.GetCurrent().User!.Value);
        sids.Should().Contain(OwnerUserSid);
        sids.Should().NotContain(BroadGroups);
    }
}
