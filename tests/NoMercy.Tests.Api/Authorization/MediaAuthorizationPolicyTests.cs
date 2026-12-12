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

using NoMercy.Authorization;
using NoMercy.Database.Models.Users;
using Xunit;
using static NoMercy.Tests.Api.Authorization.AuthorizationTestPrincipals;

namespace NoMercy.Tests.Api.Authorization;

[Trait("Category", "Authorization")]
public sealed class MediaAuthorizationPolicyTests
{
    private static readonly Guid OwnerId = Guid.NewGuid();
    private static readonly Guid ManagerId = Guid.NewGuid();
    private static readonly Guid ViewerId = Guid.NewGuid();
    private static readonly Guid OpticalId = Guid.NewGuid();
    private static readonly Guid RandomUserId = Guid.NewGuid();

    private static IMediaAuthorizationPolicy BuildPolicy(params User[] users)
    {
        UserCache cache = new();
        foreach (User user in users)
            cache.AddUser(user);

        return new MediaAuthorizationPolicy(cache);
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

    private static IMediaAuthorizationPolicy BuildHousehold() =>
        BuildPolicy(
            UserWith(OwnerId, owner: true),
            UserWith(ManagerId, manage: true),
            UserWith(ViewerId, allowed: true),
            UserWith(OpticalId, optical: true)
        );

    [Fact]
    public void Holds_Admits_TheOwner_OnEveryRight()
    {
        IMediaAuthorizationPolicy policy = BuildHousehold();

        List<string> missing = MediaPermissionCatalog
            .Keys.Where(key => !policy.Holds(PrincipalFor(OwnerId), key))
            .ToList();

        missing.Should().BeEmpty();
    }

    [Fact]
    public void Holds_Denies_AManager_OnAnOwnerRight()
    {
        IMediaAuthorizationPolicy policy = BuildHousehold();

        policy.Holds(PrincipalFor(ManagerId), MediaPermissionKeys.UsersManage).Should().BeFalse();
    }

    [Fact]
    public void Holds_Admits_AManager_OnAManagerRight()
    {
        IMediaAuthorizationPolicy policy = BuildHousehold();

        policy.Holds(PrincipalFor(ManagerId), MediaPermissionKeys.LibraryManage).Should().BeTrue();
    }

    [Fact]
    public void Holds_Admits_AViewer_OnAViewerRight()
    {
        IMediaAuthorizationPolicy policy = BuildHousehold();

        policy.Holds(PrincipalFor(ViewerId), MediaPermissionKeys.MediaRead).Should().BeTrue();
    }

    [Fact]
    public void Holds_Denies_AViewer_OnAManagerRight()
    {
        IMediaAuthorizationPolicy policy = BuildHousehold();

        policy.Holds(PrincipalFor(ViewerId), MediaPermissionKeys.LibraryManage).Should().BeFalse();
    }

    [Fact]
    public void Holds_Admits_AnOpticalUser_OnTheOpticalRightOnly()
    {
        IMediaAuthorizationPolicy policy = BuildHousehold();

        policy.Holds(PrincipalFor(OpticalId), MediaPermissionKeys.OpticalUse).Should().BeTrue();
        policy.Holds(PrincipalFor(OpticalId), MediaPermissionKeys.MediaRead).Should().BeFalse();
    }

    [Fact]
    public void Holds_Admits_AManagerWhoIsAlsoAViewer_OnBothBundles()
    {
        Guid bothId = Guid.NewGuid();
        IMediaAuthorizationPolicy policy = BuildPolicy(
            UserWith(bothId, manage: true, allowed: true)
        );

        policy.Holds(PrincipalFor(bothId), MediaPermissionKeys.LibraryManage).Should().BeTrue();
        policy.Holds(PrincipalFor(bothId), MediaPermissionKeys.MediaRead).Should().BeTrue();
    }

    [Fact]
    public void Holds_Denies_AnOwnerFlag_WhenAnotherAccountIsTheFirstOwner()
    {
        Guid secondOwnerId = Guid.NewGuid();
        IMediaAuthorizationPolicy policy = BuildPolicy(
            UserWith(OwnerId, owner: true),
            UserWith(secondOwnerId, owner: true)
        );

        policy
            .Holds(PrincipalFor(secondOwnerId), MediaPermissionKeys.UsersManage)
            .Should()
            .BeFalse();
    }

    [Fact]
    public void Holds_Denies_WhenNoAccountIsFlaggedOwner()
    {
        IMediaAuthorizationPolicy policy = BuildPolicy(UserWith(OwnerId, manage: true));

        policy.Holds(PrincipalFor(OwnerId), MediaPermissionKeys.UsersManage).Should().BeFalse();
    }

    [Fact]
    public void Holds_Denies_WhenTheCacheIsEmpty()
    {
        IMediaAuthorizationPolicy policy = BuildPolicy();

        policy.Holds(PrincipalFor(OwnerId), MediaPermissionKeys.MediaRead).Should().BeFalse();
    }

    [Fact]
    public void Holds_Denies_ACallerWhoIsNoAccount()
    {
        IMediaAuthorizationPolicy policy = BuildHousehold();

        policy.Holds(PrincipalFor(RandomUserId), MediaPermissionKeys.MediaRead).Should().BeFalse();
    }

    [Fact]
    public void Holds_Denies_ANullPrincipal()
    {
        IMediaAuthorizationPolicy policy = BuildHousehold();

        policy.Holds(null, MediaPermissionKeys.MediaRead).Should().BeFalse();
    }

    [Fact]
    public void RightsOf_ForTheOwner_IsEveryCatalogRight()
    {
        IMediaAuthorizationPolicy policy = BuildHousehold();

        policy.RightsOf(PrincipalFor(OwnerId)).Should().BeEquivalentTo(MediaPermissionCatalog.Keys);
    }

    [Fact]
    public void RightsOf_ForAViewer_IsTheViewerBundle()
    {
        IMediaAuthorizationPolicy policy = BuildHousehold();

        policy
            .RightsOf(PrincipalFor(ViewerId))
            .Should()
            .BeEquivalentTo(MediaPermissionCatalog.KeysAt(MediaPermissionLevel.Viewer));
    }

    [Fact]
    public void RightsOf_ForANullPrincipal_IsEmpty()
    {
        IMediaAuthorizationPolicy policy = BuildHousehold();

        policy.RightsOf(null).Should().BeEmpty();
    }
}
