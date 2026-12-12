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

using System.Security.Claims;
using NoMercy.Authorization;
using NoMercy.Database.Models.Users;
using Xunit;
using static NoMercy.Tests.Api.Authorization.AuthorizationTestPrincipals;

namespace NoMercy.Tests.Api.Authorization;

[Trait("Category", "Authorization")]
public sealed class MediaRoleParityTests
{
    // Wire names on purpose: the table is the contract the constants are checked against.
    private static readonly Dictionary<string, string> TodaysPolicyByKey = new()
    {
        ["playback.read"] = LegacyPolicies.MediaAccess,
        ["playback.control"] = LegacyPolicies.MediaAccess,
        ["playback.start"] = LegacyPolicies.MediaAccess,
        ["history.write"] = LegacyPolicies.MediaAccess,
        ["playback.live"] = LegacyPolicies.MediaAccess,
        ["library.read"] = LegacyPolicies.MediaAccess,
        ["media.read"] = LegacyPolicies.MediaAccess,
        ["music.read"] = LegacyPolicies.MediaAccess,
        ["playlists.manage"] = LegacyPolicies.MediaAccess,
        ["server.info"] = LegacyPolicies.MediaAccess,
        ["activity.report"] = LegacyPolicies.MediaAccess,
        ["reference.read"] = LegacyPolicies.MediaAccess,
        ["trailers.manage"] = LegacyPolicies.MediaAccess,
        ["optical.use"] = LegacyPolicies.OpticalAccess,
        ["library.manage"] = LegacyPolicies.Moderator,
        ["music.manage"] = LegacyPolicies.Moderator,
        ["visualizers.manage"] = LegacyPolicies.Moderator,
        ["optical.manage"] = LegacyPolicies.Moderator,
        ["encoder.manage"] = LegacyPolicies.Moderator,
        ["storage.browse"] = LegacyPolicies.Moderator,
        ["devices.manage"] = LegacyPolicies.Moderator,
        ["security.manage"] = LegacyPolicies.Moderator,
        ["logs.read"] = LegacyPolicies.Moderator,
        ["activity.read"] = LegacyPolicies.Moderator,
        ["activity.manage"] = LegacyPolicies.Moderator,
        ["server.configure"] = LegacyPolicies.Moderator,
        ["drivers.read"] = LegacyPolicies.Moderator,
        ["users.permissions"] = LegacyPolicies.Moderator,
        ["movies.manage"] = LegacyPolicies.Moderator,
        ["tv.manage"] = LegacyPolicies.Moderator,
        ["collections.manage"] = LegacyPolicies.Moderator,
        ["specials.manage"] = LegacyPolicies.Moderator,
        ["segments.manage"] = LegacyPolicies.Moderator,
        ["files.search"] = LegacyPolicies.Moderator,
        ["intake.manage"] = LegacyPolicies.Moderator,
        ["server.status"] = LegacyPolicies.Moderator,
        ["notifications.send"] = LegacyPolicies.Moderator,
        ["tasks.manage"] = LegacyPolicies.Moderator,
        ["reclaim.manage"] = LegacyPolicies.Moderator,
        ["users.manage"] = LegacyPolicies.Owner,
        ["drivers.manage"] = LegacyPolicies.Owner,
        ["encoder.admin"] = LegacyPolicies.Owner,
        ["storage.manage"] = LegacyPolicies.Owner,
        ["backups.manage"] = LegacyPolicies.Owner,
        ["plugins.manage"] = LegacyPolicies.Owner,
        ["server.power"] = LegacyPolicies.Owner,
        ["server.workload"] = LegacyPolicies.Owner,
        ["server.wallpaper"] = LegacyPolicies.Owner,
        ["publishers.manage"] = LegacyPolicies.Owner,
        ["analysis.run"] = LegacyPolicies.Owner,
    };

    private static readonly Guid OwnerId = Guid.NewGuid();
    private static readonly Guid SecondOwnerFlagId = Guid.NewGuid();
    private static readonly Guid ManagerId = Guid.NewGuid();
    private static readonly Guid ManagerViewerId = Guid.NewGuid();
    private static readonly Guid ViewerId = Guid.NewGuid();
    private static readonly Guid OpticalOnlyId = Guid.NewGuid();
    private static readonly Guid NoFlagsId = Guid.NewGuid();
    private static readonly Guid GuestId = Guid.NewGuid();

    private static readonly UserCache Cache = BuildCache();
    private static readonly MediaAuthorizationPolicy Policy = new(Cache);

    private static UserCache BuildCache()
    {
        UserCache cache = new();
        cache.AddUser(UserWith(OwnerId, owner: true));
        cache.AddUser(UserWith(SecondOwnerFlagId, owner: true));
        cache.AddUser(UserWith(ManagerId, manage: true));
        cache.AddUser(UserWith(ManagerViewerId, manage: true, allowed: true));
        cache.AddUser(UserWith(ViewerId, allowed: true));
        cache.AddUser(UserWith(OpticalOnlyId, optical: true));
        cache.AddUser(UserWith(NoFlagsId));
        return cache;
    }

    private static User UserWith(
        Guid id,
        bool owner = false,
        bool manage = false,
        bool allowed = false,
        bool optical = false
    ) =>
        new()
        {
            Id = id,
            Owner = owner,
            Manage = manage,
            Allowed = allowed,
            OpticalAccess = optical,
            Name = "Test user",
            Email = "test@example.invalid",
        };

    private static List<string> KeysTodayAllows(
        IReadOnlyList<User> users,
        ClaimsPrincipal principal
    ) =>
        MediaPermissionCatalog
            .Keys.Where(key =>
                LegacyPolicies.Allows(
                    users,
                    principal,
                    TodaysPolicyByKey.GetValueOrDefault(key, "")
                )
            )
            .ToList();

    private static List<string> KeysHeld(
        IMediaAuthorizationPolicy policy,
        ClaimsPrincipal principal
    ) => MediaPermissionCatalog.Keys.Where(key => policy.Holds(principal, key)).ToList();

    private static List<string> KeysTodayAllows(ClaimsPrincipal principal) =>
        KeysTodayAllows(Cache.Users, principal);

    private static List<string> KeysHeld(ClaimsPrincipal principal) => KeysHeld(Policy, principal);

    [Fact]
    public void TodaysPolicyTable_NamesEveryCatalogKey()
    {
        TodaysPolicyByKey.Keys.Should().BeEquivalentTo(MediaPermissionCatalog.Keys);
    }

    [Fact]
    public void TodaysPolicyTable_NamesOnlyTheFourLegacyPolicies()
    {
        TodaysPolicyByKey.Values.Distinct().Should().BeSubsetOf(LegacyPolicies.All);
    }

    [Theory]
    [MemberData(nameof(RoleFlagCombination.AllFlags), MemberType = typeof(RoleFlagCombination))]
    public void Holds_MatchesTodaysPolicies_ForEveryKey_AtEveryFlagCombination(
        bool owner,
        bool manage,
        bool allowed,
        bool optical
    )
    {
        RoleFlagCombination account = new(owner, manage, allowed, optical);

        List<string> held = KeysHeld(account.Policy, account.Principal);
        List<string> allowedToday = KeysTodayAllows(account.Users, account.Principal);

        held.Should().BeEquivalentTo(allowedToday);
    }

    [Fact]
    public void Holds_MatchesTodaysPolicies_ForTheOwner()
    {
        ClaimsPrincipal principal = PrincipalFor(OwnerId);

        KeysHeld(principal).Should().BeEquivalentTo(KeysTodayAllows(principal));
        KeysHeld(principal).Should().BeEquivalentTo(MediaPermissionCatalog.Keys);
    }

    [Fact]
    public void Holds_MatchesTodaysPolicies_ForAnAccountFlaggedOwnerBehindTheFirst()
    {
        ClaimsPrincipal principal = PrincipalFor(SecondOwnerFlagId);

        KeysHeld(principal).Should().BeEquivalentTo(KeysTodayAllows(principal));
    }

    [Fact]
    public void Holds_MatchesTodaysPolicies_ForAManagerWithoutTheAllowedFlag()
    {
        ClaimsPrincipal principal = PrincipalFor(ManagerId);

        KeysHeld(principal).Should().BeEquivalentTo(KeysTodayAllows(principal));
        KeysHeld(principal).Should().Contain(MediaPermissionKeys.LibraryManage);
        KeysHeld(principal).Should().NotContain(MediaPermissionKeys.PlaybackStart);
    }

    [Fact]
    public void Holds_ManageOnlyAccount_IsDeniedAViewerRightAndGrantedAManagerRight()
    {
        User manageOnly = new()
        {
            Id = Guid.NewGuid(),
            Manage = true,
            Allowed = false,
        };

        MediaRoleResolver
            .Holds(manageOnly, false, MediaPermissionKeys.PlaybackStart)
            .Should()
            .BeFalse();
        MediaRoleResolver
            .Holds(manageOnly, false, MediaPermissionKeys.LibraryManage)
            .Should()
            .BeTrue();
    }

    [Fact]
    public void Holds_MatchesTodaysPolicies_ForAManagerWhoIsAlsoAllowed()
    {
        ClaimsPrincipal principal = PrincipalFor(ManagerViewerId);

        KeysHeld(principal).Should().BeEquivalentTo(KeysTodayAllows(principal));
        KeysHeld(principal).Should().NotContain(MediaPermissionKeys.UsersManage);
    }

    [Fact]
    public void Holds_MatchesTodaysPolicies_ForAViewer()
    {
        ClaimsPrincipal principal = PrincipalFor(ViewerId);

        KeysHeld(principal).Should().BeEquivalentTo(KeysTodayAllows(principal));
        KeysHeld(principal).Should().NotContain(MediaPermissionKeys.LibraryManage);
        KeysHeld(principal).Should().NotContain(MediaPermissionKeys.OpticalUse);
    }

    [Fact]
    public void Holds_MatchesTodaysPolicies_ForAnOpticalOnlyUser()
    {
        ClaimsPrincipal principal = PrincipalFor(OpticalOnlyId);

        KeysHeld(principal).Should().BeEquivalentTo(KeysTodayAllows(principal));
        KeysHeld(principal).Should().Equal(MediaPermissionKeys.OpticalUse);
    }

    [Fact]
    public void Holds_MatchesTodaysPolicies_ForAUserWithNoFlags()
    {
        ClaimsPrincipal principal = PrincipalFor(NoFlagsId);

        KeysHeld(principal).Should().BeEmpty();
        KeysTodayAllows(principal).Should().BeEmpty();
    }

    [Fact]
    public void Holds_MatchesTodaysPolicies_ForAGuestWhoIsNoAccount()
    {
        ClaimsPrincipal principal = PrincipalFor(GuestId);

        KeysHeld(principal).Should().BeEmpty();
        KeysTodayAllows(principal).Should().BeEmpty();
    }

    [Fact]
    public void Holds_Refuses_ACallerWithoutAnIdentity()
    {
        KeysHeld(new ClaimsPrincipal(new ClaimsIdentity())).Should().BeEmpty();
    }

    [Fact]
    public void Holds_Refuses_ANullCaller()
    {
        Policy.Holds(null, MediaPermissionKeys.PlaybackRead).Should().BeFalse();
    }

    [Fact]
    public void Holds_Refuses_AnUnknownKey_EvenForTheOwner()
    {
        Policy.Holds(PrincipalFor(OwnerId), "playback.teleport").Should().BeFalse();
    }
}
