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

using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NoMercy.Authorization;
using NoMercy.Database;
using NoMercy.Database.Models.Users;
using NoMercy.NmSystem.Auth;
using NoMercy.NmSystem.Security;
using NoMercy.Setup.Auth;
using NoMercy.Setup.Dto;
using NoMercy.Storage.Drivers.Local;
using NoMercy.Tests.Setup.Infrastructure;

namespace NoMercy.Tests.Setup.Auth;

[Trait("Category", "Integration")]
[Collection(ProcessWideSetupStateCollection.Name)]
public sealed class OwnerResetSignInTests : IDisposable
{
    private readonly SqliteConnection _appConnection = new("Data Source=:memory:");
    private readonly AppDbContext _appContext;
    private readonly DbContextOptions<MediaContext> _mediaOptions;
    private readonly UserProvisioningService _owners;
    private readonly FakeTimeProvider _time = new();
    private readonly OwnerResetAllowance _allowance;
    private readonly string? _originalAppPath;
    private readonly string _tempAppPath;
    private readonly Guid _oldOwner = Guid.NewGuid();

    public OwnerResetSignInTests()
    {
        _originalAppPath = Environment.GetEnvironmentVariable("NOMERCY_APP_PATH");
        _tempAppPath = Path.Combine(Path.GetTempPath(), $"nm-owner-reset-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempAppPath);
        Environment.SetEnvironmentVariable("NOMERCY_APP_PATH", _tempAppPath);
        NoMercy.NmSystem.Information.AppFiles.CreateAppFolders();

        ServiceCollection services = new();
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        TokenStore.Initialize(services.BuildServiceProvider());

        _appConnection.Open();
        _appContext = new(
            new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_appConnection).Options
        );
        _appContext.Database.EnsureCreated();

        // A file database gives every context its own connection, as in production.
        _mediaOptions = new DbContextOptionsBuilder<MediaContext>()
            .UseSqlite($"Data Source={Path.Combine(_tempAppPath, "media.db")};Pooling=False")
            .Options;
        using (MediaContext init = new(_mediaOptions))
        {
            init.Database.EnsureCreated();
            init.Users.Add(
                new()
                {
                    Id = _oldOwner,
                    Name = "Previous owner",
                    Email = "previous@example.test",
                    Owner = true,
                    Manage = true,
                    Allowed = true,
                }
            );
            init.SaveChanges();
        }

        Mock<IDbContextFactory<MediaContext>> factory = new();
        factory
            .Setup(f => f.CreateDbContextAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new(_mediaOptions));
        _owners = new(factory.Object);
        _allowance = new(_time);
        UserCache.Current.Reset();
    }

    public void Dispose()
    {
        UserCache.Current.Reset();
        _appContext.Dispose();
        _appConnection.Dispose();
        Environment.SetEnvironmentVariable("NOMERCY_APP_PATH", _originalAppPath);
        try
        {
            if (Directory.Exists(_tempAppPath))
                Directory.Delete(_tempAppPath, recursive: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    [Fact]
    public async Task StoreNewSignInAsync_NoReset_OtherAccountIsRefused()
    {
        AuthManager authManager = BuildAuthManager();

        NewSignInOutcome outcome = await authManager.StoreNewSignInAsync(Tokens(Guid.NewGuid()));

        outcome.Should().Be(NewSignInOutcome.NotTheOwner);
        OwnerIds().Should().Equal(_oldOwner);
    }

    [Fact]
    public async Task StoreNewSignInAsync_AfterReset_OtherAccountBecomesTheOnlyOwner()
    {
        AuthManager authManager = BuildAuthManager();
        Guid newOwner = Guid.NewGuid();
        _allowance.Open();

        NewSignInOutcome outcome = await authManager.StoreNewSignInAsync(Tokens(newOwner));

        outcome.Should().Be(NewSignInOutcome.Stored);
        OwnerIds().Should().Equal(newOwner);
        User previous = ReadUser(_oldOwner);
        previous.Owner.Should().BeFalse();
        previous.Manage.Should().BeFalse();
        User current = ReadUser(newOwner);
        current.Manage.Should().BeTrue();
        current.Allowed.Should().BeTrue();
        current.Email.Should().Be("new-owner@example.test");
        UserCache
            .Current.Users.Where(user => user.Owner)
            .Select(user => user.Id)
            .Should()
            .Equal(newOwner);
    }

    [Fact]
    public async Task StoreNewSignInAsync_AfterReset_SecondOtherAccountIsRefused()
    {
        AuthManager authManager = BuildAuthManager();
        Guid newOwner = Guid.NewGuid();
        _allowance.Open();
        await authManager.StoreNewSignInAsync(Tokens(newOwner));

        NewSignInOutcome outcome = await authManager.StoreNewSignInAsync(Tokens(Guid.NewGuid()));

        outcome.Should().Be(NewSignInOutcome.NotTheOwner);
        OwnerIds().Should().Equal(newOwner);
    }

    [Fact]
    public async Task StoreNewSignInAsync_ExpiredReset_OtherAccountIsRefused()
    {
        AuthManager authManager = BuildAuthManager();
        _allowance.Open();
        _time.Advance(OwnerResetAllowance.Window + TimeSpan.FromSeconds(1));

        NewSignInOutcome outcome = await authManager.StoreNewSignInAsync(Tokens(Guid.NewGuid()));

        outcome.Should().Be(NewSignInOutcome.NotTheOwner);
        OwnerIds().Should().Equal(_oldOwner);
    }

    [Fact]
    public async Task StoreNewSignInAsync_TwoAccountsAtOnceAfterReset_GiveOneOwner()
    {
        AuthManager authManager = BuildAuthManager();
        Guid first = Guid.NewGuid();
        Guid second = Guid.NewGuid();
        _allowance.Open();

        NewSignInOutcome[] outcomes = await Task.WhenAll(
            Task.Run(() => authManager.StoreNewSignInAsync(Tokens(first))),
            Task.Run(() => authManager.StoreNewSignInAsync(Tokens(second)))
        );

        outcomes.Count(outcome => outcome == NewSignInOutcome.Stored).Should().Be(1);
        Guid winner = outcomes[0] switch
        {
            NewSignInOutcome.Stored => first,
            _ => second,
        };
        OwnerIds().Should().Equal(winner);
    }

    private AuthManager BuildAuthManager() =>
        new(
            _appContext,
            new LocalStorageDriver(),
            new AuthTokenStore(),
            _owners,
            _allowance,
            openBrowser: new RecordingBrowser().Open
        );

    private List<Guid> OwnerIds()
    {
        using MediaContext context = new(_mediaOptions);
        return context
            .Users.AsNoTracking()
            .Where(user => user.Owner)
            .Select(user => user.Id)
            .ToList();
    }

    private User ReadUser(Guid id)
    {
        using MediaContext context = new(_mediaOptions);
        return context.Users.AsNoTracking().Single(user => user.Id == id);
    }

    private static AuthResponse Tokens(Guid subject) =>
        new()
        {
            AccessToken = new JwtSecurityTokenHandler().WriteToken(
                new JwtSecurityToken(
                    issuer: "https://auth.example.test/realms/test",
                    audience: "nomercy-server",
                    claims:
                    [
                        new Claim("sub", subject.ToString()),
                        new Claim("name", "New owner"),
                        new Claim("email", "new-owner@example.test"),
                    ],
                    notBefore: DateTime.UtcNow.AddMinutes(-5),
                    expires: DateTime.UtcNow.AddHours(1)
                )
            ),
            RefreshToken = "refresh-1",
            TokenType = "Bearer",
            ExpiresIn = 3600,
        };
}
