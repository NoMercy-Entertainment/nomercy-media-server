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
using System.Reflection;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Newtonsoft.Json;
using NoMercy.Database;
using NoMercy.Database.Models.Users;
using NoMercy.Networking.Certificate;
using NoMercy.NmSystem.Auth;
using NoMercy.NmSystem.Configuration;
using NoMercy.NmSystem.Security;
using NoMercy.NmSystem.SystemCalls;
using NoMercy.Setup.Auth;
using NoMercy.Setup.Boot;
using NoMercy.Setup.Dto;
using NoMercy.Setup.Server;
using NoMercy.Setup.Ui;
using NoMercy.Storage.Drivers.Local;
using NoMercy.Tests.Setup.Infrastructure;
using NoMercyQueue.Workers;

namespace NoMercy.Tests.Setup.Auth;

/// <summary>
/// Once a server has an owner, every new sign-in path stores tokens only for that
/// owner. A server without an owner, and the owner signing in again, keep working.
/// </summary>
[Trait("Category", "Integration")]
[Collection(ProcessWideSetupStateCollection.Name)]
public sealed class NewSignInOwnerCheckTests : IDisposable
{
    private readonly AppDbContext _appContext;
    private readonly AuthTokenStore _tokenStore = new();
    private readonly RecordingBrowser _browser = new();
    private readonly SetupState _setupState = new();
    private readonly string? _originalAppPath;
    private readonly string _tempAppPath;
    private readonly string? _originalTokenClientId;
    private readonly string _originalAuthBaseUrl = ExternalServicesConfig.Current.AuthBaseUrl;
    private readonly CancellationTokenSource _appStopping = new();

    public NewSignInOwnerCheckTests()
    {
        SetupTerminalUi.ForceInteractiveForTests = false;

        _originalAppPath = Environment.GetEnvironmentVariable("NOMERCY_APP_PATH");
        _tempAppPath = Path.Combine(Path.GetTempPath(), $"nm-owner-signin-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempAppPath);
        Environment.SetEnvironmentVariable("NOMERCY_APP_PATH", _tempAppPath);
        NoMercy.NmSystem.Information.AppFiles.CreateAppFolders();

        ServiceCollection services = new();
        services.AddDataProtection().UseEphemeralDataProtectionProvider();
        TokenStore.Initialize(services.BuildServiceProvider());

        DbContextOptionsBuilder<AppDbContext> optionsBuilder = new();
        optionsBuilder.UseSqlite("Data Source=:memory:");
        _appContext = new(optionsBuilder.Options);
        _appContext.Database.OpenConnection();
        _appContext.Database.EnsureCreated();

        using AppDbContext onDisk = new();
        onDisk.Database.EnsureCreated();
        Start.Certificate = new CertificateService(NullLogger<CertificateService>.Instance, null!);

        _originalTokenClientId = ExternalServicesConfig.Current.TokenClientId;
        ExternalServicesConfig.Current.TokenClientId = "nomercy-server";

        CronWorker.SignalDatabaseReady(true);
    }

    public void Dispose()
    {
        _appStopping.Cancel();
        _appStopping.Dispose();
        SetupTerminalUi.ForceInteractiveForTests = null;
        _appContext.Database.CloseConnection();
        _appContext.Dispose();
        Start.Certificate = null;
        ExternalServicesConfig.Current.TokenClientId = _originalTokenClientId ?? "nomercy-server";
        ExternalServicesConfig.Current.AuthBaseUrl = _originalAuthBaseUrl;
        Environment.SetEnvironmentVariable("NOMERCY_APP_PATH", _originalAppPath);
        try
        {
            if (Directory.Exists(_tempAppPath))
                Directory.Delete(_tempAppPath, recursive: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    // ── AuthManager.StoreNewSignInAsync (the one gate) ───────────────────────

    [Fact]
    public async Task StoreNewSignInAsync_OtherAccount_RefusesAndStoresNothing()
    {
        AuthManager authManager = BuildAuthManager(FakeServerOwners.Of(Guid.NewGuid()));

        NewSignInOutcome outcome = await authManager.StoreNewSignInAsync(Tokens(Guid.NewGuid()));

        outcome.Should().Be(NewSignInOutcome.NotTheOwner);
        AssertNothingStored();
    }

    [Fact]
    public async Task StoreNewSignInAsync_Owner_Stores()
    {
        Guid owner = Guid.NewGuid();
        AuthManager authManager = BuildAuthManager(FakeServerOwners.Of(owner));

        NewSignInOutcome outcome = await authManager.StoreNewSignInAsync(Tokens(owner));

        outcome.Should().Be(NewSignInOutcome.Stored);
        AssertStored();
    }

    [Fact]
    public async Task StoreNewSignInAsync_NoOwner_Stores()
    {
        AuthManager authManager = BuildAuthManager(FakeServerOwners.None());

        NewSignInOutcome outcome = await authManager.StoreNewSignInAsync(Tokens(Guid.NewGuid()));

        outcome.Should().Be(NewSignInOutcome.Stored);
        AssertStored();
    }

    [Fact]
    public async Task StoreNewSignInAsync_LookupFails_RefusesAndStoresNothing()
    {
        AuthManager authManager = BuildAuthManager(FakeServerOwners.Failing());

        NewSignInOutcome outcome = await authManager.StoreNewSignInAsync(Tokens(Guid.NewGuid()));

        outcome.Should().Be(NewSignInOutcome.OwnerCheckFailed);
        AssertNothingStored();
    }

    [Fact]
    public async Task StoreNewSignInAsync_TwoAtOnceWithNoOwner_RunOneAtATime()
    {
        SlowOwners owners = new();
        AuthManager authManager = new(
            _appContext,
            new LocalStorageDriver(),
            _tokenStore,
            owners,
            openBrowser: _browser.Open
        );

        await Task.WhenAll(
            Task.Run(() => authManager.StoreNewSignInAsync(Tokens(Guid.NewGuid()))),
            Task.Run(() => authManager.StoreNewSignInAsync(Tokens(Guid.NewGuid())))
        );

        owners.MaxInFlight.Should().Be(1);
    }

    private sealed class SlowOwners : IUserProvisioningService
    {
        private int _inFlight;
        private int _maxInFlight;

        public int MaxInFlight => _maxInFlight;

        public Task ProvisionOwner(User user) => Task.CompletedTask;

        public async Task<List<Guid>> GetOwnerIds()
        {
            int now = Interlocked.Increment(ref _inFlight);
            int seen;
            while (now > (seen = _maxInFlight))
                Interlocked.CompareExchange(ref _maxInFlight, now, seen);
            await Task.Delay(300);
            Interlocked.Decrement(ref _inFlight);
            return [];
        }

        public Task MakeSoleOwner(Guid userId, string? name, string? email) => Task.CompletedTask;
    }

    // ── POST /setup/exchange ─────────────────────────────────────────────────

    [Fact]
    public async Task HandleExchange_OtherAccount_Returns403AndStoresNothing()
    {
        DefaultHttpContext context = await RunExchange(
            FakeServerOwners.Of(Guid.NewGuid()),
            Guid.NewGuid()
        );

        context.Response.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        ReadBody(context).Should().Contain("already has an owner");
        _setupState.CurrentPhase.Should().Be(SetupPhase.Unauthenticated);
        AssertNothingStored();
    }

    [Fact]
    public async Task HandleExchange_Owner_ReturnsOkAndAuthenticates()
    {
        Guid owner = Guid.NewGuid();
        DefaultHttpContext context = await RunExchange(FakeServerOwners.Of(owner), owner);

        context.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
        _setupState.CurrentPhase.Should().Be(SetupPhase.Authenticated);
        AssertStored();
    }

    [Fact]
    public async Task HandleExchange_NoOwner_ReturnsOkAndAuthenticates()
    {
        DefaultHttpContext context = await RunExchange(FakeServerOwners.None(), Guid.NewGuid());

        context.Response.StatusCode.Should().Be(StatusCodes.Status200OK);
        _setupState.CurrentPhase.Should().Be(SetupPhase.Authenticated);
        AssertStored();
    }

    [Fact]
    public async Task HandleExchange_LookupFails_Returns403AndStoresNothing()
    {
        DefaultHttpContext context = await RunExchange(FakeServerOwners.Failing(), Guid.NewGuid());

        context.Response.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        ReadBody(context).Should().Contain("could not check its owner");
        _setupState.CurrentPhase.Should().Be(SetupPhase.Unauthenticated);
        AssertNothingStored();
    }

    // ── GET /sso-callback ────────────────────────────────────────────────────

    [Fact]
    public async Task HandleSsoCallback_OtherAccount_RefusesAndStoresNothing()
    {
        DefaultHttpContext context = await RunSsoCallback(
            FakeServerOwners.Of(Guid.NewGuid()),
            Guid.NewGuid()
        );

        ReadBody(context).Should().Contain("already has an owner");
        _setupState.CurrentPhase.Should().Be(SetupPhase.Unauthenticated);
        _setupState.ErrorMessage.Should().Contain("already has an owner");
        AssertNothingStored();
    }

    [Fact]
    public async Task HandleSsoCallback_Owner_Authenticates()
    {
        Guid owner = Guid.NewGuid();
        DefaultHttpContext context = await RunSsoCallback(FakeServerOwners.Of(owner), owner);

        ReadBody(context).Should().Contain("Authentication Successful");
        _setupState.IsAuthenticated.Should().BeTrue();
        AssertStored();
        await Task.Delay(300);
    }

    [Fact]
    public async Task HandleSsoCallback_NoOwner_Authenticates()
    {
        DefaultHttpContext context = await RunSsoCallback(FakeServerOwners.None(), Guid.NewGuid());

        ReadBody(context).Should().Contain("Authentication Successful");
        AssertStored();
        await Task.Delay(300);
    }

    [Fact]
    public async Task HandleSsoCallback_LookupFails_RefusesAndStoresNothing()
    {
        DefaultHttpContext context = await RunSsoCallback(
            FakeServerOwners.Failing(),
            Guid.NewGuid()
        );

        ReadBody(context).Should().Contain("could not check its owner");
        _setupState.CurrentPhase.Should().Be(SetupPhase.Unauthenticated);
        AssertNothingStored();
    }

    // ── SetupEndpoints device-code poll ──────────────────────────────────────

    [Fact]
    public async Task PollDeviceGrant_OtherAccount_RefusesAndStoresNothing()
    {
        await RunSetupDevicePoll(FakeServerOwners.Of(Guid.NewGuid()), Guid.NewGuid());

        _setupState.CurrentPhase.Should().Be(SetupPhase.Unauthenticated);
        _setupState.ErrorMessage.Should().Contain("already has an owner");
        AssertNothingStored();
    }

    [Fact]
    public async Task PollDeviceGrant_Owner_Authenticates()
    {
        Guid owner = Guid.NewGuid();
        await RunSetupDevicePoll(FakeServerOwners.Of(owner), owner);

        _setupState.IsAuthenticated.Should().BeTrue();
        AssertStored();
    }

    [Fact]
    public async Task PollDeviceGrant_NoOwner_Authenticates()
    {
        await RunSetupDevicePoll(FakeServerOwners.None(), Guid.NewGuid());

        _setupState.IsAuthenticated.Should().BeTrue();
        AssertStored();
    }

    [Fact]
    public async Task PollDeviceGrant_LookupFails_RefusesAndStoresNothing()
    {
        await RunSetupDevicePoll(FakeServerOwners.Failing(), Guid.NewGuid());

        _setupState.CurrentPhase.Should().Be(SetupPhase.Unauthenticated);
        _setupState.ErrorMessage.Should().Contain("could not check its owner");
        AssertNothingStored();
    }

    // ── BootOrchestrator headless device-code poll ───────────────────────────

    [Fact]
    public async Task BootDeviceCode_OtherAccount_EndsAndStoresNothing()
    {
        string outcome = await RunBootDeviceCode(
            FakeServerOwners.Of(Guid.NewGuid()),
            Guid.NewGuid()
        );

        outcome.Should().Be("Ended");
        _setupState.CurrentPhase.Should().Be(SetupPhase.Unauthenticated);
        _setupState.ErrorMessage.Should().Contain("already has an owner");
        AssertNothingStored();
    }

    [Fact]
    public async Task BootDeviceCode_Owner_IsGranted()
    {
        Guid owner = Guid.NewGuid();
        string outcome = await RunBootDeviceCode(FakeServerOwners.Of(owner), owner);

        outcome.Should().Be("Granted");
        AssertStored();
    }

    [Fact]
    public async Task BootDeviceCode_NoOwner_IsGranted()
    {
        string outcome = await RunBootDeviceCode(FakeServerOwners.None(), Guid.NewGuid());

        outcome.Should().Be("Granted");
        AssertStored();
    }

    [Fact]
    public async Task BootDeviceCode_LookupFails_EndsAndStoresNothing()
    {
        string outcome = await RunBootDeviceCode(FakeServerOwners.Failing(), Guid.NewGuid());

        outcome.Should().Be("Ended");
        _setupState.CurrentPhase.Should().Be(SetupPhase.Unauthenticated);
        AssertNothingStored();
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private AuthManager BuildAuthManager(FakeServerOwners owners) =>
        new(_appContext, new LocalStorageDriver(), _tokenStore, owners, openBrowser: _browser.Open);

    private SetupEndpoints BuildEndpoints(FakeServerOwners owners)
    {
        Mock<IHostApplicationLifetime> lifetime = new();
        lifetime.SetupGet(l => l.ApplicationStopping).Returns(_appStopping.Token);
        return new(
            _setupState,
            BuildAuthManager(owners),
            Mock.Of<IServerRegistrationService>(),
            new RealHttpClientFactory(),
            lifetime.Object
        );
    }

    private async Task<DefaultHttpContext> RunExchange(FakeServerOwners owners, Guid subject)
    {
        using LoopbackHttpServer server = new();
        server.Handler = _ => new(200, TokenJson(subject));
        using ExternalServicesConfigScope scope = new(authBaseUrl: server.BaseUrl);

        DefaultHttpContext context = BuildContext("POST", "/setup/exchange");
        context.Request.Body = new MemoryStream(
            Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(new { code = "code-1" }))
        );
        await BuildEndpoints(owners).HandleRequestAsync(context);
        return context;
    }

    private async Task<DefaultHttpContext> RunSsoCallback(FakeServerOwners owners, Guid subject)
    {
        using LoopbackHttpServer server = new();
        server.Handler = _ => new(200, TokenJson(subject));
        using ExternalServicesConfigScope scope = new(authBaseUrl: server.BaseUrl);

        DefaultHttpContext context = BuildContext("GET", "/sso-callback");
        context.Request.QueryString = new("?code=code-1");
        await BuildEndpoints(owners).HandleRequestAsync(context);
        return context;
    }

    private async Task RunSetupDevicePoll(FakeServerOwners owners, Guid subject)
    {
        using LoopbackHttpServer server = new();
        server.Handler = _ => new(200, TokenJson(subject));
        ExternalServicesConfig.Current.AuthBaseUrl = server.BaseUrl;

        MethodInfo poll =
            typeof(SetupEndpoints).GetMethod(
                "PollDeviceGrant",
                BindingFlags.NonPublic | BindingFlags.Instance
            ) ?? throw new MissingMethodException("PollDeviceGrant");

        DeviceAuthResponse device = new()
        {
            DeviceCode = "device-code-1",
            UserCode = "AAAA-BBBB",
            ExpiresIn = 30,
            Interval = 1,
        };
        await (Task)poll.Invoke(BuildEndpoints(owners), [device, "verifier-1"])!;
    }

    private async Task<string> RunBootDeviceCode(FakeServerOwners owners, Guid subject)
    {
        using LoopbackHttpServer server = new();
        server.Handler = request =>
            request.Path.Contains("/auth/device") switch
            {
                true => new(
                    200,
                    """
                    {"device_code":"dc-1","user_code":"AAAA-BBBB","verification_uri":"http://127.0.0.1/device","verification_uri_complete":"http://127.0.0.1/device?user_code=AAAA-BBBB","interval":1,"expires_in":600}
                    """
                ),
                false => new(200, TokenJson(subject)),
            };
        ExternalServicesConfig.Current.AuthBaseUrl = server.BaseUrl;

        BootOrchestrator orchestrator = new(
            _setupState,
            BuildAuthManager(owners),
            Mock.Of<IApiKeyLoader>(),
            Mock.Of<IDegradedModeRecovery>(),
            Mock.Of<IServerRegistrationService>(),
            new AuthTokenStore(),
            new CertificateService(NullLogger<CertificateService>.Instance, null!),
            new RealHttpClientFactory()
        );

        MethodInfo attempt =
            typeof(BootOrchestrator).GetMethod(
                "RunOneDeviceCodeAttemptAsync",
                BindingFlags.NonPublic | BindingFlags.Instance
            ) ?? throw new MissingMethodException("RunOneDeviceCodeAttemptAsync");

        using CancellationTokenSource cts = new(TimeSpan.FromSeconds(30));
        Task task = (Task)attempt.Invoke(orchestrator, [cts.Token])!;
        await task;
        return task.GetType().GetProperty("Result")!.GetValue(task)!.ToString()!;
    }

    private void AssertNothingStored()
    {
        _appContext
            .Configuration.AsNoTracking()
            .Any(c => c.Key == "auth_access_token")
            .Should()
            .BeFalse();
        _tokenStore.AccessToken.Should().BeNull();
    }

    private void AssertStored()
    {
        _appContext
            .Configuration.AsNoTracking()
            .Any(c => c.Key == "auth_access_token")
            .Should()
            .BeTrue();
        _tokenStore.AccessToken.Should().NotBeNullOrEmpty();
        _browser.Opened.Should().OnlyContain(url => url.Contains("prompt=none"));
    }

    private static AuthResponse Tokens(Guid subject) =>
        new()
        {
            AccessToken = Jwt(subject),
            RefreshToken = "refresh-1",
            TokenType = "Bearer",
            ExpiresIn = 3600,
        };

    private static string TokenJson(Guid subject) => JsonConvert.SerializeObject(Tokens(subject));

    private static string Jwt(Guid subject) =>
        new JwtSecurityTokenHandler().WriteToken(
            new JwtSecurityToken(
                issuer: "https://auth.example.test/realms/test",
                audience: "nomercy-server",
                claims: [new Claim("sub", subject.ToString())],
                notBefore: DateTime.UtcNow.AddMinutes(-5),
                expires: DateTime.UtcNow.AddHours(1)
            )
        );

    private static DefaultHttpContext BuildContext(string method, string path)
    {
        DefaultHttpContext context = new();
        context.Request.Method = method;
        context.Request.Path = path;
        context.Request.Host = HostString.FromUriComponent("localhost:7626");
        context.Response.Body = new MemoryStream();
        return context;
    }

    private static string ReadBody(HttpContext context)
    {
        context.Response.Body.Position = 0;
        using StreamReader reader = new(context.Response.Body, Encoding.UTF8, leaveOpen: true);
        return reader.ReadToEnd();
    }

    private sealed class RealHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }
}
