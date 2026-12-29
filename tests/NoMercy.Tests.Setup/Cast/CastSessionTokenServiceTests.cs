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
using Newtonsoft.Json;
using NoMercy.Networking.Discovery;
using NoMercy.NmSystem.Auth;
using NoMercy.NmSystem.Configuration;
using NoMercy.Setup.Cast;
using NoMercy.Setup.Dto;
using NoMercy.Tests.Setup.Infrastructure;

namespace NoMercy.Tests.Setup.Cast;

/// <summary>
/// A cast session token is minted for the user who casts: the exchange subject is the
/// caller's bearer, failures mint nothing, mints are rate limited, logs hold no token.
/// </summary>
[Collection(ProcessWideSetupStateCollection.Name)]
[Trait("Category", "Unit")]
public sealed class CastSessionTokenServiceTests
{
    private static string CreateJwt(
        string issuer,
        Guid sub,
        string? azp = "nomercy-ui",
        string marker = "caller"
    )
    {
        List<System.Security.Claims.Claim> claims =
        [
            new("sub", sub.ToString()),
            new("marker", marker),
        ];
        if (azp is not null)
            claims.Add(new("azp", azp));

        JwtSecurityToken token = new(
            issuer: issuer,
            audience: "nomercy-server",
            claims: claims,
            notBefore: DateTime.UtcNow.AddMinutes(-5),
            expires: DateTime.UtcNow.AddHours(1)
        );
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    private static string ExchangeJson(string? refreshToken = null) =>
        JsonConvert.SerializeObject(
            new AuthResponse
            {
                AccessToken = "exchanged-access-token",
                RefreshToken = refreshToken,
                TokenType = "Bearer",
                ExpiresIn = 3600,
            }
        );

    private static Task<LaunchCustomData?> Mint(
        CastSessionTokenService service,
        string? bearer,
        Guid userId,
        Ulid? deviceId = null
    ) =>
        service.MintAsync(
            bearer,
            userId,
            "server-1",
            "https://server1.nomercy.app",
            deviceId ?? Ulid.NewUlid(),
            CastIntent.Idle()
        );

    [Fact]
    public async Task MintAsync_DeviceIdentityGiven_LaunchDataCarriesFingerprintAndName()
    {
        using LoopbackHttpServer server = new();
        Guid callerId = Guid.NewGuid();
        server.Handler = _ => new(200, ExchangeJson());
        using ExternalServicesConfigScope scope = new(authBaseUrl: server.BaseUrl);
        Ulid deviceId = Ulid.NewUlid();
        string fingerprint = Guid.NewGuid().ToString();

        LaunchCustomData? result = await new CastSessionTokenService().MintAsync(
            CreateJwt(server.BaseUrl, callerId),
            callerId,
            "server-1",
            "https://server1.nomercy.app",
            deviceId,
            CastIntent.Idle(),
            deviceFingerprint: fingerprint,
            deviceName: "Living room"
        );

        Assert.NotNull(result);
        Assert.Equal(deviceId.ToString(), result.DeviceId);
        Assert.Equal(fingerprint, result.DeviceFingerprint);
        Assert.Equal("Living room", result.DeviceName);
    }

    [Fact]
    public void LaunchCustomData_Serialized_UsesTheAgreedFieldNames()
    {
        LaunchCustomData data = new()
        {
            DeviceId = "01ARZ3NDEKTSV4RRFFQ69G5FAV",
            DeviceFingerprint = "fp-1",
            DeviceName = "Living room",
        };

        Newtonsoft.Json.Linq.JObject json = Newtonsoft.Json.Linq.JObject.Parse(
            JsonConvert.SerializeObject(data)
        );

        Assert.Equal("fp-1", (string?)json["device_fingerprint"]);
        Assert.Equal("Living room", (string?)json["device_name"]);
        Assert.Equal("01ARZ3NDEKTSV4RRFFQ69G5FAV", (string?)json["device_id"]);
    }

    [Fact]
    public void LaunchCustomData_NoDeviceIdentity_OmitsTheOptionalFields()
    {
        Newtonsoft.Json.Linq.JObject json = Newtonsoft.Json.Linq.JObject.Parse(
            JsonConvert.SerializeObject(new LaunchCustomData())
        );

        Assert.False(json.ContainsKey("device_fingerprint"));
        Assert.False(json.ContainsKey("device_name"));
    }

    [Fact]
    public async Task MintAsync_NoCallerBearer_ReturnsNull()
    {
        Assert.Null(await Mint(new(), null, Guid.NewGuid()));
        Assert.Null(await Mint(new(), "  ", Guid.NewGuid()));
    }

    [Fact]
    public async Task MintAsync_ExchangeBody_SubjectIsTheCallersTokenAndNeverTheServers()
    {
        using LoopbackHttpServer server = new();
        Guid callerId = Guid.NewGuid();
        string callerJwt = CreateJwt(server.BaseUrl, callerId, azp: "nomercy-ui");
        string serverJwt = CreateJwt(server.BaseUrl, Guid.NewGuid(), "nomercy-server", "server");
        new AuthTokenStore().SetAccessToken(serverJwt);

        string? body = null;
        server.Handler = req =>
        {
            body = req.Body;
            return new(200, ExchangeJson());
        };
        using ExternalServicesConfigScope scope = new(authBaseUrl: server.BaseUrl);

        LaunchCustomData? result = await Mint(new(), callerJwt, callerId);

        Assert.NotNull(result);
        Assert.NotNull(body);
        Dictionary<string, string> form = ParseForm(body);
        Assert.Equal(callerJwt, form["subject_token"]);
        Assert.DoesNotContain(serverJwt, body);
        Assert.Equal("nomercy-ui", form["client_id"]);
        Assert.Equal("urn:ietf:params:oauth:token-type:access_token", form["requested_token_type"]);
        Assert.Equal("nomercy-cast-receiver", form["audience"]);
    }

    [Fact]
    public async Task MintAsync_Success_CarriesAnAccessTokenAndNoRefreshToken()
    {
        using LoopbackHttpServer server = new();
        Guid callerId = Guid.NewGuid();
        server.Handler = _ => new(200, ExchangeJson(refreshToken: "must-not-leak"));
        using ExternalServicesConfigScope scope = new(authBaseUrl: server.BaseUrl);
        Ulid deviceId = Ulid.NewUlid();

        LaunchCustomData? result = await Mint(
            new(),
            CreateJwt(server.BaseUrl, callerId),
            callerId,
            deviceId
        );

        Assert.NotNull(result);
        Assert.Equal("exchanged-access-token", result.AccessToken);
        Assert.Null(result.RefreshToken);
        Assert.Equal(callerId.ToString(), result.UserId);
        Assert.Equal(deviceId.ToString(), result.DeviceId);
        Assert.NotEmpty(result.CastSessionId);
    }

    [Fact]
    public async Task MintAsync_ExchangeFailsOrAborts_MintsNothing()
    {
        using LoopbackHttpServer server = new();
        Guid callerId = Guid.NewGuid();
        string jwt = CreateJwt(server.BaseUrl, callerId);
        using ExternalServicesConfigScope scope = new(authBaseUrl: server.BaseUrl);

        server.Handler = _ => new(403, "{\"error\":\"not_allowed\"}");
        Assert.Null(await Mint(new(), jwt, callerId));

        server.Handler = _ => LoopbackResponse.Aborted();
        Assert.Null(await Mint(new(), jwt, callerId));

        server.Handler = _ => new(200, JsonConvert.SerializeObject(new AuthResponse()));
        Assert.Null(await Mint(new(), jwt, callerId));
    }

    [Theory]
    [InlineData("issuer")]
    [InlineData("azp")]
    [InlineData("sub")]
    [InlineData("garbage")]
    public async Task MintAsync_UnusableCallerToken_NeverReachesTheExchange(string defect)
    {
        using LoopbackHttpServer server = new();
        Guid callerId = Guid.NewGuid();
        int exchanges = 0;
        server.Handler = _ =>
        {
            exchanges++;
            return new(200, ExchangeJson());
        };
        using ExternalServicesConfigScope scope = new(authBaseUrl: server.BaseUrl);

        string bearer = defect switch
        {
            "issuer" => CreateJwt("https://auth.example.com/realms/Other", callerId),
            "azp" => CreateJwt(server.BaseUrl, callerId, azp: null),
            "sub" => CreateJwt(server.BaseUrl, Guid.NewGuid()),
            _ => "not-a-jwt-at-all",
        };

        Assert.Null(await Mint(new(), bearer, callerId));
        Assert.Equal(0, exchanges);
    }

    [Fact]
    public async Task MintAsync_BurstFromOneUser_IsRefusedAfterTheLimit()
    {
        using LoopbackHttpServer server = new();
        Guid callerId = Guid.NewGuid();
        int exchanges = 0;
        server.Handler = _ =>
        {
            Interlocked.Increment(ref exchanges);
            return new(200, ExchangeJson());
        };
        using ExternalServicesConfigScope scope = new(authBaseUrl: server.BaseUrl);
        string jwt = CreateJwt(server.BaseUrl, callerId);
        CastSessionTokenService service = new();

        for (int i = 0; i < CastSessionTokenService.MaxMintsPerWindow; i++)
            Assert.NotNull(await Mint(service, jwt, callerId));

        Assert.Null(await Mint(service, jwt, callerId));
        Assert.Equal(CastSessionTokenService.MaxMintsPerWindow, exchanges);

        Guid other = Guid.NewGuid();
        Assert.NotNull(await Mint(service, CreateJwt(server.BaseUrl, other), other));
    }

    [Fact]
    public async Task MintAsync_LogLine_NamesTheSessionAndHoldsNoTokenText()
    {
        using LoopbackHttpServer server = new();
        Guid callerId = Guid.NewGuid();
        string jwt = CreateJwt(server.BaseUrl, callerId, azp: "nomercy-ui");
        server.Handler = _ => new(200, ExchangeJson(refreshToken: "refresh-secret"));
        using ExternalServicesConfigScope scope = new(authBaseUrl: server.BaseUrl);
        List<string> lines = [];
        CastSessionTokenService service = new() { MintLog = lines.Add };
        Ulid deviceId = Ulid.NewUlid();

        LaunchCustomData? result = await Mint(service, jwt, callerId, deviceId);

        Assert.NotNull(result);
        string line = Assert.Single(lines);
        Assert.Contains($"sub={callerId}", line);
        Assert.Contains("azp=nomercy-ui", line);
        Assert.Contains($"device_id={deviceId}", line);
        Assert.Contains($"cast_session_id={result.CastSessionId}", line);
        Assert.DoesNotContain(jwt, line);
        Assert.DoesNotContain("exchanged-access-token", line);
        Assert.DoesNotContain("refresh-secret", line);
        Assert.DoesNotContain("eyJ", line);
    }

    private static string ReceiverPairJson(
        string audience = "nomercy-cast-receiver",
        int refreshExpiresIn = 3600,
        string? refreshToken = "receiver-refresh-token"
    ) =>
        JsonConvert.SerializeObject(
            new AuthResponse
            {
                AccessToken = new JwtSecurityTokenHandler().WriteToken(
                    new JwtSecurityToken(
                        audience: audience,
                        claims: [new("sub", Guid.NewGuid().ToString())],
                        expires: DateTime.UtcNow.AddMinutes(5)
                    )
                ),
                RefreshToken = refreshToken,
                TokenType = "Bearer",
                ExpiresIn = 300,
                RefreshExpiresIn = refreshExpiresIn,
            }
        );

    private static Task<ReceiverSessionResult> MintReceiver(
        CastSessionTokenService service,
        string? bearer,
        Guid userId
    ) => service.MintReceiverSessionAsync(bearer, userId);

    [Fact]
    public async Task MintReceiverSessionAsync_OwnUser_GetsAPairForTheReceiverAudience()
    {
        using LoopbackHttpServer server = new();
        Guid callerId = Guid.NewGuid();
        string? body = null;
        server.Handler = req =>
        {
            body = req.Body;
            return new(200, ReceiverPairJson());
        };
        using ExternalServicesConfigScope scope = new(authBaseUrl: server.BaseUrl);
        string callerJwt = CreateJwt(server.BaseUrl, callerId);

        ReceiverSessionResult result = await MintReceiver(new(), callerJwt, callerId);

        Assert.Equal(ReceiverSessionOutcome.Minted, result.Outcome);
        Assert.NotNull(result.Session);
        Assert.Equal("receiver-refresh-token", result.Session.RefreshToken);
        Assert.Equal(300, result.Session.ExpiresIn);
        Assert.Equal(
            "nomercy-cast-receiver",
            new JwtSecurityTokenHandler()
                .ReadJwtToken(result.Session.AccessToken)
                .Audiences.Single()
        );
        Assert.NotNull(body);
        Dictionary<string, string> form = ParseForm(body);
        Assert.Equal(callerJwt, form["subject_token"]);
        Assert.Equal("nomercy-cast-receiver", form["audience"]);
        Assert.Equal(
            "urn:ietf:params:oauth:token-type:refresh_token",
            form["requested_token_type"]
        );
        Assert.Equal("openid", form["scope"]);
    }

    [Fact]
    public async Task MintReceiverSessionAsync_TokenForAnotherAudience_IsRefused()
    {
        using LoopbackHttpServer server = new();
        Guid callerId = Guid.NewGuid();
        server.Handler = _ => new(200, ReceiverPairJson(audience: "nomercy-server"));
        using ExternalServicesConfigScope scope = new(authBaseUrl: server.BaseUrl);

        ReceiverSessionResult result = await MintReceiver(
            new(),
            CreateJwt(server.BaseUrl, callerId),
            callerId
        );

        Assert.Equal(ReceiverSessionOutcome.Failed, result.Outcome);
        Assert.Null(result.Session);
    }

    [Theory]
    [InlineData(0, "receiver-refresh-token")]
    [InlineData(CastSessionTokenService.MaxReceiverRefreshSeconds + 1, "receiver-refresh-token")]
    [InlineData(3600, null)]
    public async Task MintReceiverSessionAsync_RefreshOutsideTheBound_IsRefused(
        int refreshExpiresIn,
        string? refreshToken
    )
    {
        using LoopbackHttpServer server = new();
        Guid callerId = Guid.NewGuid();
        server.Handler = _ =>
            new(200, ReceiverPairJson("nomercy-cast-receiver", refreshExpiresIn, refreshToken));
        using ExternalServicesConfigScope scope = new(authBaseUrl: server.BaseUrl);

        ReceiverSessionResult result = await MintReceiver(
            new(),
            CreateJwt(server.BaseUrl, callerId),
            callerId
        );

        Assert.Equal(ReceiverSessionOutcome.Failed, result.Outcome);
        Assert.Null(result.Session);
    }

    [Fact]
    public async Task MintReceiverSessionAsync_NoUsableCaller_NeverReachesTheExchange()
    {
        using LoopbackHttpServer server = new();
        Guid callerId = Guid.NewGuid();
        server.Handler = _ => new(200, ReceiverPairJson());
        using ExternalServicesConfigScope scope = new(authBaseUrl: server.BaseUrl);

        ReceiverSessionResult missing = await MintReceiver(new(), null, callerId);
        ReceiverSessionResult foreign = await MintReceiver(
            new(),
            CreateJwt(server.BaseUrl, Guid.NewGuid()),
            callerId
        );

        Assert.Equal(ReceiverSessionOutcome.Denied, missing.Outcome);
        Assert.Equal(ReceiverSessionOutcome.Denied, foreign.Outcome);
        Assert.Equal(0, server.RequestCount);
    }

    [Fact]
    public async Task MintReceiverSessionAsync_BurstFromOneUser_IsRateLimited()
    {
        using LoopbackHttpServer server = new();
        Guid callerId = Guid.NewGuid();
        server.Handler = _ => new(200, ReceiverPairJson());
        using ExternalServicesConfigScope scope = new(authBaseUrl: server.BaseUrl);
        string jwt = CreateJwt(server.BaseUrl, callerId);
        CastSessionTokenService service = new();

        for (int i = 0; i < CastSessionTokenService.MaxMintsPerWindow; i++)
            Assert.Equal(
                ReceiverSessionOutcome.Minted,
                (await MintReceiver(service, jwt, callerId)).Outcome
            );

        Assert.Equal(
            ReceiverSessionOutcome.RateLimited,
            (await MintReceiver(service, jwt, callerId)).Outcome
        );
        Assert.Equal(CastSessionTokenService.MaxMintsPerWindow, server.RequestCount);
    }

    [Fact]
    public async Task MintReceiverSessionAsync_Success_LogsTheMintWithoutTokenText()
    {
        using LoopbackHttpServer server = new();
        Guid callerId = Guid.NewGuid();
        server.Handler = _ => new(200, ReceiverPairJson());
        using ExternalServicesConfigScope scope = new(authBaseUrl: server.BaseUrl);
        List<string> lines = [];
        CastSessionTokenService service = new() { MintLog = lines.Add };

        ReceiverSessionResult result = await MintReceiver(
            service,
            CreateJwt(server.BaseUrl, callerId, azp: "nomercy-ui"),
            callerId
        );

        Assert.NotNull(result.Session);
        string line = Assert.Single(lines);
        Assert.Contains($"sub={callerId}", line);
        Assert.Contains("azp=nomercy-ui", line);
        Assert.Contains("receiver-session", line);
        Assert.DoesNotContain("receiver-refresh-token", line);
        Assert.DoesNotContain(result.Session.AccessToken, line);
        Assert.DoesNotContain("eyJ", line);
    }

    [Fact(DisplayName = "cast-behavior 5: each cast names this server and the user who casts")]
    public async Task MintAsync_CastsOfTwoAccounts_EachNamesThisServerAndItsOwnUser()
    {
        using LoopbackHttpServer server = new();
        List<string> subjects = [];
        server.Handler = request =>
        {
            subjects.Add(ParseForm(request.Body)["subject_token"]);
            return new(200, ExchangeJson());
        };
        using ExternalServicesConfigScope scope = new(authBaseUrl: server.BaseUrl);
        CastSessionTokenService service = new();
        Guid firstUser = Guid.NewGuid();
        Guid secondUser = Guid.NewGuid();
        string firstJwt = CreateJwt(server.BaseUrl, firstUser);
        string secondJwt = CreateJwt(server.BaseUrl, secondUser);

        LaunchCustomData? first = await Mint(service, firstJwt, firstUser);
        LaunchCustomData? second = await Mint(service, secondJwt, secondUser);

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal([firstJwt, secondJwt], subjects);
        Assert.Equal(firstUser.ToString(), first.UserId);
        Assert.Equal(secondUser.ToString(), second.UserId);
        Assert.All(
            [first, second],
            data =>
            {
                Assert.Equal("server-1", data.ServerId);
                Assert.Equal("https://server1.nomercy.app", data.ServerUrl);
            }
        );
        Assert.NotEqual(first.CastSessionId, second.CastSessionId);
    }

    [Theory(DisplayName = "cast-behavior 30: the launch names the address the server has now")]
    [InlineData("https://public.example.com:7626", "https://public.example.com:7626")]
    [InlineData("", null)]
    public void ServerUrl_ExternalAddressKnownOrNot_NamesTheReachableOne(
        string externalAddress,
        string? expected
    )
    {
        Mock<INetworkDiscovery> discovery = new();
        discovery.Setup(network => network.ExternalAddress).Returns(externalAddress);

        string url = CastLaunchOrigin.ServerUrl(discovery.Object);

        Assert.Equal(expected ?? ExternalServicesConfig.Current.ApiBaseUrl, url);
    }

    private static Dictionary<string, string> ParseForm(string body) =>
        body.Split('&')
            .Select(pair => pair.Split('=', 2))
            .ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1].Replace('+', ' ')));
}
