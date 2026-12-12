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

using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NoMercy.Api.Middleware;
using NoMercy.Authorization;
using NoMercy.Authorization.LiveIngest;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Storage;
using NoMercy.Database.Models.Users;
using NoMercy.Service.Authorization;
using Xunit;
using static NoMercy.Tests.Api.Authorization.AuthorizationTestPrincipals;

namespace NoMercy.Tests.Api.Authorization;

[Trait("Category", "Authorization")]
public sealed class AuthorizationDenyPrecisionTests
{
    private static readonly Guid OwnerId = Guid.Parse("aa000000-0000-0000-0000-000000000001");
    private static readonly Guid ManagerId = Guid.Parse("bb000000-0000-0000-0000-000000000002");
    private static readonly Guid AllowedId = Guid.Parse("cc000000-0000-0000-0000-000000000003");
    private static readonly Guid BlockedId = Guid.Parse("dd000000-0000-0000-0000-000000000004");

    private static User OwnerUser => UserWith(OwnerId, "Owner", owner: true);

    private static User ManagerUser => UserWith(ManagerId, "Manager", manage: true, allowed: true);

    private static User AllowedUser => UserWith(AllowedId, "Allowed", allowed: true);

    private static User BlockedUser => UserWith(BlockedId, "Blocked");

    private static User UserWith(
        Guid id,
        string name,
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
            Name = name,
            Email = $"{name.ToLowerInvariant()}@example.invalid",
        };

    private static IAuthorizationService BuildRightPolicyService(UserCache cache)
    {
        ServiceCollection services = new();
        services.AddLogging();
        services.AddSingleton<IUserCache>(cache);
        services.AddSingleton<IMediaAuthorizationPolicy, MediaAuthorizationPolicy>();
        services.AddScoped<IAuthorizationHandler, MediaPermissionHandler>();
        services.AddAuthorization();
        services.AddSingleton<IAuthorizationPolicyProvider, MediaPermissionPolicyProvider>();
        ServiceProvider provider = services.BuildServiceProvider();
        return provider.GetRequiredService<IAuthorizationService>();
    }

    private static async Task<bool> Admits(User caller, string key, params User[] others)
    {
        UserCache cache = new();
        cache.AddUser(caller);
        foreach (User other in others)
            cache.AddUser(other);

        AuthorizationResult result = await BuildRightPolicyService(cache)
            .AuthorizeAsync(PrincipalFor(caller.Id), key);

        return result.Succeeded;
    }

    [Fact]
    public async Task OwnerRight_Denies_WhenPrincipalIsManagerNotOwner()
    {
        bool admitted = await Admits(ManagerUser, MediaPermissionKeys.UsersManage, OwnerUser);

        admitted.Should().BeFalse();
    }

    [Fact]
    public async Task OwnerRight_Admits_WhenPrincipalIsOwnerRegardlessOfManageFlag()
    {
        bool admitted = await Admits(OwnerUser, MediaPermissionKeys.UsersManage);

        admitted.Should().BeTrue();
    }

    [Fact]
    public async Task ManagerRight_Admits_WhenPrincipalIsManager()
    {
        bool admitted = await Admits(ManagerUser, MediaPermissionKeys.LibraryManage);

        admitted.Should().BeTrue();
    }

    [Fact]
    public async Task ManagerRight_Admits_WhenPrincipalIsOwnerWithoutManageFlag()
    {
        bool admitted = await Admits(OwnerUser, MediaPermissionKeys.LibraryManage);

        admitted.Should().BeTrue();
    }

    [Fact]
    public async Task ManagerRight_Denies_WhenPrincipalHasAllowedButNotManageOrOwner()
    {
        bool admitted = await Admits(AllowedUser, MediaPermissionKeys.LibraryManage);

        admitted.Should().BeFalse();
    }

    [Fact]
    public async Task ViewerRight_Admits_WhenPrincipalHasAllowedFlag()
    {
        bool admitted = await Admits(AllowedUser, MediaPermissionKeys.MediaRead);

        admitted.Should().BeTrue();
    }

    [Fact]
    public async Task ViewerRight_Admits_WhenPrincipalIsOwnerWithoutAllowedFlag()
    {
        bool admitted = await Admits(OwnerUser, MediaPermissionKeys.MediaRead);

        admitted.Should().BeTrue();
    }

    [Fact]
    public async Task ViewerRight_Denies_WhenPrincipalIsInCacheButAllowedFalse()
    {
        bool admitted = await Admits(BlockedUser, MediaPermissionKeys.MediaRead);

        admitted.Should().BeFalse();
    }

    [Fact]
    public void Holds_Denies_WhenPrincipalIdMatchesNonOwnerInMultiUserCache()
    {
        UserCache cache = new();
        cache.AddUser(OwnerUser);
        cache.AddUser(ManagerUser);
        MediaAuthorizationPolicy policy = new(cache);

        bool result = policy.Holds(PrincipalFor(ManagerId), MediaPermissionKeys.UsersManage);

        result.Should().BeFalse();
    }

    [Fact]
    public void Holds_Admits_WhenPrincipalIdMatchesOwnerInMultiUserCache()
    {
        UserCache cache = new();
        cache.AddUser(ManagerUser);
        cache.AddUser(AllowedUser);
        cache.AddUser(OwnerUser);
        MediaAuthorizationPolicy policy = new(cache);

        bool result = policy.Holds(PrincipalFor(OwnerId), MediaPermissionKeys.UsersManage);

        result.Should().BeTrue();
    }

    [Fact]
    public void Policy_SeesUserAddedAfterConstruction()
    {
        UserCache cache = new();
        MediaAuthorizationPolicy policy = new(cache);

        bool beforeAdd = policy.Holds(PrincipalFor(AllowedId), MediaPermissionKeys.MediaRead);
        cache.AddUser(AllowedUser);
        bool afterAdd = policy.Holds(PrincipalFor(AllowedId), MediaPermissionKeys.MediaRead);

        beforeAdd.Should().BeFalse();
        afterAdd.Should().BeTrue();
    }

    [Fact]
    public void Policy_DeniesAfterAllowedFlagRevokedViaUpdateUser()
    {
        UserCache cache = new();
        cache.AddUser(AllowedUser);
        MediaAuthorizationPolicy policy = new(cache);

        bool beforeRevoke = policy.Holds(PrincipalFor(AllowedId), MediaPermissionKeys.MediaRead);
        cache.UpdateUser(UserWith(AllowedId, "Allowed"));
        bool afterRevoke = policy.Holds(PrincipalFor(AllowedId), MediaPermissionKeys.MediaRead);

        beforeRevoke.Should().BeTrue();
        afterRevoke.Should().BeFalse();
    }

    [Fact]
    public void Policy_DeniesAfterUserRemovedFromCache()
    {
        UserCache cache = new();
        cache.AddUser(AllowedUser);
        MediaAuthorizationPolicy policy = new(cache);

        bool beforeRemove = policy.Holds(PrincipalFor(AllowedId), MediaPermissionKeys.MediaRead);
        cache.RemoveUser(AllowedUser);
        bool afterRemove = policy.Holds(PrincipalFor(AllowedId), MediaPermissionKeys.MediaRead);

        beforeRemove.Should().BeTrue();
        afterRemove.Should().BeFalse();
    }
}

[Trait("Category", "Authorization")]
public sealed class FolderAccessDenyPrecisionTests : IAsyncLifetime, IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<MediaContext> _dbOptions;

    private static readonly Ulid KnownFolderId = Ulid.NewUlid();
    private static readonly Guid KnownUserId = Guid.NewGuid();

    public FolderAccessDenyPrecisionTests()
    {
        _connection = new($"DataSource={Guid.NewGuid():N};Mode=Memory;Cache=Shared");
        _connection.Open();

        _dbOptions = new DbContextOptionsBuilder<MediaContext>()
            .UseSqlite(_connection)
            .AddInterceptors(new SqliteNormalizeSearchInterceptor())
            .Options;

        using MediaContext ctx = new(_dbOptions);
        ctx.Database.EnsureCreated();

        Driver driver = new()
        {
            Id = Driver.SystemLocalDriverId,
            Name = "Local",
            Type = "local",
            Config = "{}",
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow,
        };
        ctx.Drivers.Add(driver);

        Folder folder = new()
        {
            Id = KnownFolderId,
            Path = "/media",
            DriverId = Driver.SystemLocalDriverId,
        };
        ctx.Folders.Add(folder);

        User user = new()
        {
            Id = KnownUserId,
            Name = "Known",
            Email = "k@nm.tv",
            Allowed = true,
        };
        ctx.Users.Add(user);
        ctx.SaveChanges();
    }

    public async Task InitializeAsync()
    {
        UserCache.Current.Reset();
        await using MediaContext ctx = new(_dbOptions);
        await UserCache.Current.InitializeAsync(ctx);
    }

    public Task DisposeAsync()
    {
        UserCache.Current.Reset();
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        _connection.Close();
        _connection.Dispose();
    }

    private static FolderAccessMiddleware BuildMiddleware(RequestDelegate next) =>
        new(
            next,
            UserCache.Current,
            new LiveIngestKeyStore(),
            NullLogger<FolderAccessMiddleware>.Instance
        );

    private static HttpContext BuildContext(string path, ClaimsPrincipal? user = null)
    {
        DefaultHttpContext context = new();
        context.Request.Path = path;
        context.Response.Body = new MemoryStream();
        if (user is not null)
            context.User = user;
        return context;
    }

    [Fact]
    public async Task Denies_WithForbidden_WhenSubIsGuidEmptyString()
    {
        bool nextCalled = false;
        FolderAccessMiddleware middleware = BuildMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });
        HttpContext context = BuildContext(
            $"/{KnownFolderId}/some-file.mkv",
            user: PrincipalFor(Guid.Empty.ToString())
        );

        await middleware.InvokeAsync(context);

        nextCalled.Should().BeFalse();
        context.Response.StatusCode.Should().Be((int)HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Allows_WhenFolderIdsEmptyAndPathLooksLikeUlid()
    {
        UserCache.Current.Reset();
        bool nextCalled = false;
        FolderAccessMiddleware middleware = BuildMiddleware(_ =>
        {
            nextCalled = true;
            return Task.CompletedTask;
        });
        Ulid ulidLookingPath = Ulid.NewUlid();
        HttpContext context = BuildContext($"/{ulidLookingPath}/some-file.mkv");

        await middleware.InvokeAsync(context);

        nextCalled.Should().BeTrue();
    }
}
