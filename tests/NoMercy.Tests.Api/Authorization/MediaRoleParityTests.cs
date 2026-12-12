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

namespace NoMercy.Tests.Api.Authorization;

[Trait("Category", "Authorization")]
public sealed class MediaRoleParityTests
{
    private const string OwnerPolicy = "Owner";
    private const string ModeratorPolicy = "Moderator";
    private const string MediaAccessPolicy = "MediaAccess";
    private const string OpticalAccessPolicy = "OpticalAccess";

    private static readonly Dictionary<string, string> TodaysPolicyByKey = new()
    {
        [MediaPermissionKeys.PlaybackRead] = MediaAccessPolicy,
        [MediaPermissionKeys.PlaybackControl] = MediaAccessPolicy,
        [MediaPermissionKeys.PlaybackStart] = MediaAccessPolicy,
        [MediaPermissionKeys.HistoryWrite] = MediaAccessPolicy,
        [MediaPermissionKeys.PlaybackLive] = MediaAccessPolicy,
        [MediaPermissionKeys.LibraryRead] = MediaAccessPolicy,
        [MediaPermissionKeys.MediaRead] = MediaAccessPolicy,
        [MediaPermissionKeys.MusicRead] = MediaAccessPolicy,
        [MediaPermissionKeys.PlaylistsManage] = MediaAccessPolicy,
        [MediaPermissionKeys.ServerInfo] = MediaAccessPolicy,
        [MediaPermissionKeys.ActivityReport] = MediaAccessPolicy,
        [MediaPermissionKeys.OpticalUse] = OpticalAccessPolicy,
        [MediaPermissionKeys.LibraryManage] = ModeratorPolicy,
        [MediaPermissionKeys.MediaManage] = ModeratorPolicy,
        [MediaPermissionKeys.MusicManage] = ModeratorPolicy,
        [MediaPermissionKeys.VisualizersManage] = ModeratorPolicy,
        [MediaPermissionKeys.OpticalManage] = ModeratorPolicy,
        [MediaPermissionKeys.EncoderManage] = ModeratorPolicy,
        [MediaPermissionKeys.StorageBrowse] = ModeratorPolicy,
        [MediaPermissionKeys.DevicesManage] = ModeratorPolicy,
        [MediaPermissionKeys.SecurityManage] = ModeratorPolicy,
        [MediaPermissionKeys.LogsRead] = ModeratorPolicy,
        [MediaPermissionKeys.ActivityRead] = ModeratorPolicy,
        [MediaPermissionKeys.ActivityManage] = ModeratorPolicy,
        [MediaPermissionKeys.ServerConfigure] = ModeratorPolicy,
        [MediaPermissionKeys.DriversRead] = ModeratorPolicy,
        [MediaPermissionKeys.UsersPermissions] = ModeratorPolicy,
        [MediaPermissionKeys.UsersManage] = OwnerPolicy,
        [MediaPermissionKeys.DriversManage] = OwnerPolicy,
        [MediaPermissionKeys.ServerAdmin] = OwnerPolicy,
        [MediaPermissionKeys.EncoderAdmin] = OwnerPolicy,
        [MediaPermissionKeys.StorageManage] = OwnerPolicy,
        [MediaPermissionKeys.BackupsManage] = OwnerPolicy,
        [MediaPermissionKeys.PluginsManage] = OwnerPolicy,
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

    private static ClaimsPrincipal PrincipalFor(Guid userId)
    {
        List<Claim> claims = [new(ClaimTypes.NameIdentifier, userId.ToString())];
        return new(new ClaimsIdentity(claims, "TestScheme"));
    }

    private static bool TodaysPolicyAllows(ClaimsPrincipal principal, string key) =>
        TodaysPolicyByKey[key] switch
        {
            OwnerPolicy => Policy.IsOwner(principal),
            ModeratorPolicy => Policy.IsModerator(principal),
            MediaAccessPolicy => Policy.IsAllowed(principal),
            OpticalAccessPolicy => Policy.IsOpticalAccess(principal),
            _ => false,
        };

    private static List<string> KeysTodayAllows(ClaimsPrincipal principal) =>
        MediaPermissionCatalog.Keys.Where(key => TodaysPolicyAllows(principal, key)).ToList();

    private static List<string> KeysHeld(ClaimsPrincipal principal) =>
        MediaPermissionCatalog.Keys.Where(key => Policy.Holds(principal, key)).ToList();

    [Fact]
    public void TodaysPolicyTable_NamesEveryCatalogKey()
    {
        TodaysPolicyByKey.Keys.Should().BeEquivalentTo(MediaPermissionCatalog.Keys);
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
