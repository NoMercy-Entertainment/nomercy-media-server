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
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging.Abstractions;
using NoMercy.Authorization;
using NoMercy.Database.Models.Users;
using NoMercy.Service.Authorization;
using Xunit;
using static NoMercy.Tests.Api.Authorization.AuthorizationTestPrincipals;

namespace NoMercy.Tests.Api.Authorization;

[Trait("Category", "Authorization")]
public sealed class MediaPermissionHandlerTests
{
    private static readonly Guid OwnerId = Guid.NewGuid();
    private static readonly Guid ManagerId = Guid.NewGuid();
    private static readonly Guid ViewerId = Guid.NewGuid();
    private static readonly Guid StrangerId = Guid.NewGuid();

    private static MediaPermissionHandler BuildHandler()
    {
        UserCache cache = new();
        cache.AddUser(UserWith(OwnerId, owner: true));
        cache.AddUser(UserWith(ManagerId, manage: true));
        cache.AddUser(UserWith(ViewerId, allowed: true));

        return new(
            new MediaAuthorizationPolicy(cache),
            NullLogger<MediaPermissionHandler>.Instance
        );
    }

    private static User UserWith(
        Guid id,
        bool owner = false,
        bool manage = false,
        bool allowed = false
    ) =>
        new()
        {
            Id = id,
            Owner = owner,
            Manage = manage,
            Allowed = allowed,
            Name = "Test user",
            Email = "test@example.invalid",
        };

    private static async Task<bool> Succeeds(
        MediaPermissionHandler handler,
        ClaimsPrincipal user,
        string key
    )
    {
        AuthorizationHandlerContext context = new(
            [new MediaPermissionRequirement(key)],
            user,
            null
        );

        await handler.HandleAsync(context);

        return context.HasSucceeded;
    }

    [Fact]
    public async Task HandleAsync_Succeeds_ForTheOwner_OnAnOwnerRight()
    {
        MediaPermissionHandler handler = BuildHandler();

        bool succeeded = await Succeeds(
            handler,
            PrincipalFor(OwnerId),
            MediaPermissionKeys.UsersManage
        );

        succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task HandleAsync_Denies_AManager_OnAnOwnerRight()
    {
        MediaPermissionHandler handler = BuildHandler();

        bool succeeded = await Succeeds(
            handler,
            PrincipalFor(ManagerId),
            MediaPermissionKeys.UsersManage
        );

        succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task HandleAsync_Succeeds_ForAManager_OnAManagerRight()
    {
        MediaPermissionHandler handler = BuildHandler();

        bool succeeded = await Succeeds(
            handler,
            PrincipalFor(ManagerId),
            MediaPermissionKeys.LibraryManage
        );

        succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task HandleAsync_Succeeds_ForAViewer_OnAViewerRight()
    {
        MediaPermissionHandler handler = BuildHandler();

        bool succeeded = await Succeeds(
            handler,
            PrincipalFor(ViewerId),
            MediaPermissionKeys.MediaRead
        );

        succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task HandleAsync_Denies_AViewer_OnAManagerRight()
    {
        MediaPermissionHandler handler = BuildHandler();

        bool succeeded = await Succeeds(
            handler,
            PrincipalFor(ViewerId),
            MediaPermissionKeys.LibraryManage
        );

        succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task HandleAsync_Denies_ACallerWhoIsNoAccount()
    {
        MediaPermissionHandler handler = BuildHandler();

        bool succeeded = await Succeeds(
            handler,
            PrincipalFor(StrangerId),
            MediaPermissionKeys.MediaRead
        );

        succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task HandleAsync_DoesNotThrow_AndDenies_WhenThePolicyThrows()
    {
        MediaPermissionHandler handler = new(
            new ThrowingPolicy(),
            NullLogger<MediaPermissionHandler>.Instance
        );

        bool succeeded = await Succeeds(
            handler,
            PrincipalFor(OwnerId),
            MediaPermissionKeys.UsersManage
        );

        succeeded.Should().BeFalse();
    }

    private sealed class ThrowingPolicy : IMediaAuthorizationPolicy
    {
        public bool Holds(ClaimsPrincipal? principal, string key) =>
            throw new InvalidOperationException("policy check exploded");
    }
}
