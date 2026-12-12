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
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NoMercy.Authorization;
using NoMercy.Database.Models.Users;
using NoMercy.Service.Authorization;
using Xunit;

namespace NoMercy.Tests.Api.Authorization;

[Trait("Category", "Authorization")]
public sealed class MediaPermissionPolicyProviderTests
{
    private static readonly string[] LegacyPolicyNames =
    [
        "Owner",
        "Moderator",
        "MediaAccess",
        "OpticalAccess",
    ];

    private static (MediaPermissionPolicyProvider provider, AuthorizationOptions options) Build()
    {
        AuthorizationOptions options = new();
        foreach (string name in LegacyPolicyNames)
            options.AddPolicy(name, policy => policy.RequireAuthenticatedUser());

        return (new MediaPermissionPolicyProvider(Options.Create(options)), options);
    }

    private static (MediaAuthorizationHandler handler, UserCache cache) BuildHandler()
    {
        UserCache cache = new();
        MediaAuthorizationHandler handler = new(
            new MediaAuthorizationPolicy(cache),
            NullLogger<MediaAuthorizationHandler>.Instance
        );
        return (handler, cache);
    }

    private static ClaimsPrincipal PrincipalFor(Guid userId)
    {
        List<Claim> claims = [new(ClaimTypes.NameIdentifier, userId.ToString())];
        return new(new ClaimsIdentity(claims, "TestScheme"));
    }

    private static async Task<bool> Succeeds(
        MediaAuthorizationHandler handler,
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

    [Theory]
    [InlineData(MediaPermissionKeys.PlaybackStart)]
    [InlineData(MediaPermissionKeys.LibraryManage)]
    [InlineData(MediaPermissionKeys.PluginsManage)]
    [InlineData(MediaPermissionKeys.OpticalUse)]
    public async Task GetPolicyAsync_RequiresTheKey_ForACatalogKey(string key)
    {
        (MediaPermissionPolicyProvider provider, _) = Build();

        AuthorizationPolicy? policy = await provider.GetPolicyAsync(key);

        policy.Should().NotBeNull();
        policy!
            .Requirements.OfType<MediaPermissionRequirement>()
            .Should()
            .ContainSingle()
            .Which.Key.Should()
            .Be(key);
    }

    [Fact]
    public async Task GetPolicyAsync_RequiresAnAuthenticatedUser_ForACatalogKey()
    {
        (MediaPermissionPolicyProvider provider, _) = Build();

        AuthorizationPolicy? policy = await provider.GetPolicyAsync(
            MediaPermissionKeys.PlaybackRead
        );

        policy!
            .Requirements.OfType<DenyAnonymousAuthorizationRequirement>()
            .Should()
            .ContainSingle();
    }

    [Theory]
    [InlineData("Owner")]
    [InlineData("Moderator")]
    [InlineData("MediaAccess")]
    [InlineData("OpticalAccess")]
    public async Task GetPolicyAsync_ReturnsTheRegisteredPolicy_ForALegacyName(string name)
    {
        (MediaPermissionPolicyProvider provider, AuthorizationOptions options) = Build();

        AuthorizationPolicy? policy = await provider.GetPolicyAsync(name);

        policy.Should().BeSameAs(options.GetPolicy(name));
        policy!.Requirements.OfType<MediaPermissionRequirement>().Should().BeEmpty();
    }

    [Theory]
    [InlineData("playback.teleport")]
    [InlineData("Playback.Read")]
    [InlineData("")]
    public async Task GetPolicyAsync_Refuses_AnUnknownName(string name)
    {
        (MediaPermissionPolicyProvider provider, _) = Build();

        AuthorizationPolicy? policy = await provider.GetPolicyAsync(name);

        policy.Should().BeNull();
    }

    [Fact]
    public async Task GetDefaultPolicyAsync_ReturnsTheDefaultOfTheOptions()
    {
        (MediaPermissionPolicyProvider provider, AuthorizationOptions options) = Build();

        AuthorizationPolicy policy = await provider.GetDefaultPolicyAsync();

        policy.Should().BeSameAs(options.DefaultPolicy);
    }

    [Fact]
    public async Task Handler_Succeeds_WhenTheCallersBundleHoldsTheKey()
    {
        (MediaAuthorizationHandler handler, UserCache cache) = BuildHandler();
        Guid viewerId = Guid.NewGuid();
        cache.AddUser(new User { Id = viewerId, Allowed = true });

        bool succeeded = await Succeeds(
            handler,
            PrincipalFor(viewerId),
            MediaPermissionKeys.PlaybackStart
        );

        succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task Handler_Fails_WhenTheCallersBundleLacksTheKey()
    {
        (MediaAuthorizationHandler handler, UserCache cache) = BuildHandler();
        Guid viewerId = Guid.NewGuid();
        cache.AddUser(new User { Id = viewerId, Allowed = true });

        bool succeeded = await Succeeds(
            handler,
            PrincipalFor(viewerId),
            MediaPermissionKeys.PluginsManage
        );

        succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task Handler_Fails_ForAKeyOutsideTheCatalog_EvenForTheOwner()
    {
        (MediaAuthorizationHandler handler, UserCache cache) = BuildHandler();
        Guid ownerId = Guid.NewGuid();
        cache.AddUser(new User { Id = ownerId, Owner = true });

        bool succeeded = await Succeeds(handler, PrincipalFor(ownerId), "playback.teleport");

        succeeded.Should().BeFalse();
    }
}
