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

using System.Web;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NoMercy.Database;
using NoMercy.NmSystem.Auth;
using NoMercy.NmSystem.Configuration;
using NoMercy.NmSystem.Security;
using NoMercy.Setup.Auth;
using NoMercy.Storage.Drivers.Local;
using NoMercy.Tests.Setup.Infrastructure;

namespace NoMercy.Tests.Setup.Auth;

[Collection(ProcessWideSetupStateCollection.Name)]
[Trait("Category", "Unit")]
public sealed class SilentOfflineUpgradeTests : IDisposable
{
    private const string RedirectUri = "http://localhost:7626/sso-callback";

    private readonly AppDbContext _appContext;
    private readonly AuthTokenStore _authTokenStore = new();

    public SilentOfflineUpgradeTests()
    {
        ServiceCollection services = new();
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        TokenStore.Initialize(services.BuildServiceProvider());

        DbContextOptionsBuilder<AppDbContext> optionsBuilder = new();
        optionsBuilder.UseSqlite("Data Source=:memory:");
        _appContext = new(optionsBuilder.Options);
        _appContext.Database.OpenConnection();
        _appContext.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _appContext.Database.CloseConnection();
        _appContext.Dispose();
        _authTokenStore.SetAccessToken(null);
    }

    private AuthManager CreateManager(SilentUpgradeSettings settings, Action<string> openBrowser) =>
        new(
            _appContext,
            new LocalStorageDriver(),
            _authTokenStore,
            FakeServerOwners.None(),
            null,
            settings,
            openBrowser
        );

    [Fact]
    public void DeviceCodeBody_AsksForNoOfflineAccess_SoTheBrowserKeepsItsSsoSession()
    {
        List<KeyValuePair<string, string>> body = AuthManager.BuildDeviceCodeRequestBody(
            "my-client",
            "challenge-abc"
        );

        string scope = body.Single(pair => pair.Key == "scope").Value;
        scope.Split(' ').Should().BeEquivalentTo("openid", "email", "profile");
    }

    [Fact]
    public void SilentUpgradeUrl_AsksForOfflineAccessWithoutAPrompt()
    {
        string url = AuthManager.BuildSilentUpgradeUrl(
            "https://auth.example.test/realms/test/",
            "my-client",
            RedirectUri,
            "challenge-abc",
            "state-1"
        );

        System.Collections.Specialized.NameValueCollection query = HttpUtility.ParseQueryString(
            new Uri(url).Query
        );
        query["prompt"].Should().Be("none");
        query["scope"].Should().Be("openid offline_access email profile");
        query["code_challenge_method"].Should().Be("S256");
        query["code_challenge"].Should().Be("challenge-abc");
        query["redirect_uri"].Should().Be(RedirectUri);
        query["state"].Should().Be("state-1");
        query["response_type"].Should().Be("code");
        new Uri(url).AbsolutePath.Should().Be("/realms/test/protocol/openid-connect/auth");
    }

    [Fact]
    public async Task StartSilentUpgradeAsync_LoginRequired_KeepsTheOnlineTokenAndSchedulesARetry()
    {
        _authTokenStore.SetAccessToken("online-access-token");
        SilentUpgradeSettings settings = new() { MaxAttempts = 3 };
        AuthManager manager = null!;
        manager = CreateManager(
            settings,
            url =>
            {
                string state = HttpUtility.ParseQueryString(new Uri(url).Query)["state"]!;
                manager.FailSilentUpgrade(state, "login_required");
            }
        );

        bool upgraded = await manager.StartSilentUpgradeAsync(RedirectUri);

        upgraded.Should().BeFalse();
        _authTokenStore.AccessToken.Should().Be("online-access-token");
        manager.SilentUpgradeRetryPending.Should().BeTrue();
    }

    [Fact]
    public async Task StartSilentUpgradeAsync_NoCallbackInTime_KeepsTheOnlineTokenAndSchedulesARetry()
    {
        _authTokenStore.SetAccessToken("online-access-token");
        SilentUpgradeSettings settings = new()
        {
            CallbackWait = TimeSpan.FromMilliseconds(50),
            MaxAttempts = 3,
        };
        AuthManager manager = CreateManager(settings, _ => { });

        bool upgraded = await manager.StartSilentUpgradeAsync(RedirectUri);

        upgraded.Should().BeFalse();
        _authTokenStore.AccessToken.Should().Be("online-access-token");
        manager.SilentUpgradeRetryPending.Should().BeTrue();
    }

    [Fact]
    public async Task StartSilentUpgradeAsync_AttemptsUsedUp_StopsRetrying()
    {
        _authTokenStore.SetAccessToken("online-access-token");
        SilentUpgradeSettings settings = new()
        {
            CallbackWait = TimeSpan.FromMilliseconds(20),
            MaxAttempts = 2,
        };
        AuthManager manager = CreateManager(settings, _ => { });

        await manager.StartSilentUpgradeAsync(RedirectUri);
        manager.SilentUpgradeRetryPending.Should().BeTrue();
        await manager.StartSilentUpgradeAsync(RedirectUri);

        manager.SilentUpgradeRetryPending.Should().BeFalse();
        _authTokenStore.AccessToken.Should().Be("online-access-token");
    }

    [Fact]
    public async Task FailSilentUpgrade_UnknownState_IsIgnored()
    {
        SilentUpgradeSettings settings = new() { CallbackWait = TimeSpan.FromMilliseconds(20) };
        AuthManager manager = CreateManager(settings, _ => { });
        await manager.StartSilentUpgradeAsync(RedirectUri);

        manager.IsSilentUpgradeState("not-the-state").Should().BeFalse();
    }

    // The Launcher signed the user in through its own window; a browser tab after that
    // is a second sign-in surface (nomercy-media-server#727).
    [Fact]
    public async Task UpgradeAfterNewSignIn_InAServerTheLauncherStarted_OpensNoBrowser()
    {
        List<string> opened = [];
        SilentUpgradeSettings settings = new()
        {
            CallbackWait = TimeSpan.FromMilliseconds(20),
            LauncherOwnsSignIn = true,
        };
        AuthManager manager = CreateManager(settings, opened.Add);

        await manager.UpgradeAfterNewSignInAsync(RedirectUri);

        opened.Should().BeEmpty();
    }
}
