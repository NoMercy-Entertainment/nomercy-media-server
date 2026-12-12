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

using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.Database;
using NoMercy.Networking.Certificate;
using NoMercy.NmSystem.Auth;
using NoMercy.NmSystem.Configuration;
using NoMercy.NmSystem.Dto;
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

namespace NoMercy.Tests.Setup.Server;

/// <summary>
/// Requirement: the setup routes send the device sign-in code only to a local
/// address. On any other address the code goes to the server console and log,
/// and the sign-in still completes.
/// </summary>
[Trait("Category", "Integration")]
[Collection(ProcessWideSetupStateCollection.Name)]
public sealed class SetupEndpointsDeviceCodeHostTests : IDisposable
{
    private const string UserCode = "WXYZ-9876";
    private const string VerificationUri = "https://auth.example.test/device";
    private const string CompleteUri = VerificationUri + "?user_code=" + UserCode;

    private readonly AppDbContext _appContext;
    private readonly AuthManager _authManager;
    private readonly SetupState _setupState = new();
    private readonly string? _originalAppPath;
    private readonly string _tempAppPath;
    private readonly string? _originalTokenClientId;
    private readonly CancellationTokenSource _appStoppingCts = new();
    private readonly ConcurrentQueue<string> _logged = new();

    public SetupEndpointsDeviceCodeHostTests()
    {
        SetupTerminalUi.ForceInteractiveForTests = false;

        _originalAppPath = Environment.GetEnvironmentVariable("NOMERCY_APP_PATH");
        _tempAppPath = Path.Combine(Path.GetTempPath(), $"nm-codehost-{Guid.NewGuid():N}");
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

        _authManager = new(
            _appContext,
            new LocalStorageDriver(),
            new AuthTokenStore(),
            FakeServerOwners.None(),
            openBrowser: new RecordingBrowser().Open
        );

        using AppDbContext onDisk = new();
        onDisk.Database.EnsureCreated();
        Start.Certificate = new CertificateService(NullLogger<CertificateService>.Instance, null!);

        _originalTokenClientId = ExternalServicesConfig.Current.TokenClientId;
        ExternalServicesConfig.Current.TokenClientId = "nomercy-server";

        CronWorker.SignalDatabaseReady(true);
        Logger.LogEmitted += Capture;
    }

    public void Dispose()
    {
        Logger.LogEmitted -= Capture;
        _appStoppingCts.Cancel();
        _appStoppingCts.Dispose();
        SetupTerminalUi.ForceInteractiveForTests = null;
        _appContext.Database.CloseConnection();
        _appContext.Dispose();
        Start.Certificate = null;
        ExternalServicesConfig.Current.TokenClientId = _originalTokenClientId ?? "nomercy-server";
        Environment.SetEnvironmentVariable("NOMERCY_APP_PATH", _originalAppPath);
        try
        {
            if (Directory.Exists(_tempAppPath))
                Directory.Delete(_tempAppPath, recursive: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    [Theory]
    [InlineData("localhost:7626")]
    [InlineData("127.0.0.1:7626")]
    [InlineData("192.168.1.50:7626")]
    [InlineData("203.0.113.7")]
    [InlineData("[2001:db8::5]:7626")]
    [InlineData("mynas:7626")]
    [InlineData("mynas.local:7626")]
    [InlineData("MYNAS.LOCAL")]
    [InlineData("mynas.lan")]
    [InlineData("mynas.home.arpa")]
    [InlineData("192-168-1-50.00000000-0000-4000-8000-000000000001.nomercy.tv:7626")]
    public async Task DeviceCode_LocalAddress_ResponseCarriesTheCode(string host)
    {
        using LoopbackHttpServer server = BuildServer(tokenSuccessBody: null);
        using ExternalServicesConfigScope scope = new(authBaseUrl: server.BaseUrl);

        string body = await SendAsync(BuildEndpoints(), "POST", "/setup/device-code", host);

        JObject json = JObject.Parse(body);
        Assert.Equal(UserCode, json.Value<string>("user_code"));
        Assert.Equal(CompleteUri, json.Value<string>("verification_uri_complete"));
    }

    [Theory]
    [InlineData("media.example.com")]
    [InlineData("media.example.com:7626")]
    [InlineData("nomercy.tv.example.org")]
    [InlineData("media.notnomercy.tv")]
    [InlineData("mynas.local.example.net")]
    [InlineData("")]
    public async Task DeviceCode_OtherAddress_NoSetupResponseCarriesTheCode(string host)
    {
        using LoopbackHttpServer server = BuildServer(tokenSuccessBody: null);
        using ExternalServicesConfigScope scope = new(authBaseUrl: server.BaseUrl);
        SetupEndpoints endpoints = BuildEndpoints();

        string deviceBody = await SendAsync(endpoints, "POST", "/setup/device-code", host);

        JObject json = JObject.Parse(deviceBody);
        Assert.Null(json["user_code"]);
        Assert.Null(json["verification_uri_complete"]);
        Assert.True(json.Value<bool>("code_in_server_log"));
        Assert.DoesNotContain(UserCode, deviceBody);

        (string Method, string Path)[] others =
        [
            ("GET", "/setup"),
            ("GET", "/setup/setup.js"),
            ("GET", "/setup/config"),
            ("GET", "/setup/status"),
            ("GET", "/setup/qr"),
            ("GET", "/setup/silent-sso"),
            ("GET", "/setup/device-code"),
            ("GET", "/setup/unknown"),
            ("POST", "/setup/retry"),
        ];
        foreach ((string method, string path) in others)
        {
            string body = await SendAsync(endpoints, method, path, host);
            Assert.DoesNotContain(UserCode, body);
        }
    }

    [Fact]
    public async Task DeviceCode_OtherAddress_WritesCodeAndAddressToTheLog()
    {
        using LoopbackHttpServer server = BuildServer(tokenSuccessBody: null);
        using ExternalServicesConfigScope scope = new(authBaseUrl: server.BaseUrl);

        await SendAsync(BuildEndpoints(), "POST", "/setup/device-code", "media.example.com");

        Assert.Contains(_logged, line => line.Contains(UserCode));
        Assert.Contains(_logged, line => line.Contains(CompleteUri));
    }

    [Fact]
    public async Task DeviceCode_OtherAddress_PollStillCompletesTheSignIn()
    {
        using LoopbackHttpServer server = BuildServer(SuccessTokenBody());
        using ExternalServicesConfigScope scope = new(authBaseUrl: server.BaseUrl);

        string body = await SendAsync(
            BuildEndpoints(),
            "POST",
            "/setup/device-code",
            "media.example.com"
        );
        Assert.DoesNotContain(UserCode, body);

        DateTime deadline = DateTime.UtcNow.AddSeconds(30);
        while (_setupState.CurrentPhase < SetupPhase.Authenticated && DateTime.UtcNow < deadline)
            await Task.Delay(50);

        Assert.True(
            _setupState.CurrentPhase >= SetupPhase.Authenticated,
            $"expected at least Authenticated, was {_setupState.CurrentPhase}"
        );
    }

    [Fact]
    public async Task SetupPage_CodeKeptOnServer_TellsTheOwnerWhereToReadIt()
    {
        SetupEndpoints endpoints = BuildEndpoints();

        string html = await SendAsync(endpoints, "GET", "/setup", "media.example.com");
        string js = await SendAsync(endpoints, "GET", "/setup/setup.js", "media.example.com");

        Assert.Contains("id=\"code-on-server\"", html);
        Assert.Contains("console window", html);
        Assert.Contains("docker logs", html);
        Assert.Contains("\"log\" folder", html);
        Assert.Contains("network IP address", html);
        Assert.Contains("data.code_in_server_log", js);
        Assert.Contains("el(\"code-on-server\")", js);
    }

    private void Capture(LogEntry entry) => _logged.Enqueue(entry.Message);

    private SetupEndpoints BuildEndpoints()
    {
        Mock<IHostApplicationLifetime> lifetime = new();
        lifetime.SetupGet(l => l.ApplicationStopping).Returns(_appStoppingCts.Token);
        return new(
            _setupState,
            _authManager,
            new NoOpRegistrationService(),
            new RealHttpClientFactory(),
            lifetime.Object
        );
    }

    private static async Task<string> SendAsync(
        SetupEndpoints endpoints,
        string method,
        string path,
        string host
    )
    {
        DefaultHttpContext context = new();
        context.Request.Method = method;
        context.Request.Path = path;
        if (host.Length > 0)
            context.Request.Host = HostString.FromUriComponent(host);
        MemoryStream responseBody = new();
        context.Response.Body = responseBody;

        await endpoints.HandleRequestAsync(context);

        return Encoding.UTF8.GetString(responseBody.ToArray());
    }

    private static LoopbackHttpServer BuildServer(string? tokenSuccessBody)
    {
        LoopbackHttpServer server = new();
        server.Handler = request =>
        {
            if (request.Path.EndsWith("/device"))
                return new(
                    200,
                    JsonConvert.SerializeObject(
                        new DeviceAuthResponse
                        {
                            UserCode = UserCode,
                            VerificationUri = VerificationUri,
                            VerificationUriComplete = CompleteUri,
                            DeviceCode = "device-code-xyz",
                            ExpiresIn = 600,
                            Interval = 1,
                        }
                    )
                );

            return tokenSuccessBody switch
            {
                null => new(400, "{\"error\":\"authorization_pending\"}"),
                _ => new(200, tokenSuccessBody),
            };
        };
        return server;
    }

    private static string SuccessTokenBody()
    {
        string jwt = new JwtSecurityTokenHandler().WriteToken(
            new JwtSecurityToken(
                issuer: "https://auth.nomercy.tv/realms/NoMercyTV",
                audience: "nomercy-server",
                claims: [new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())],
                notBefore: DateTime.UtcNow.AddMinutes(-5),
                expires: DateTime.UtcNow.AddHours(1)
            )
        );
        return JsonConvert.SerializeObject(
            new AuthResponse
            {
                AccessToken = jwt,
                RefreshToken = "refresh-1",
                TokenType = "Bearer",
                ExpiresIn = 3600,
            }
        );
    }

    private sealed class RealHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new();
    }

    private sealed class NoOpRegistrationService : IServerRegistrationService
    {
        public Task Init(int maxRetries = 5) => Task.CompletedTask;

        public Task GetTunnelAvailability() => Task.CompletedTask;
    }
}
