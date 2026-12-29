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
using System.Net;
using System.Net.Http.Headers;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NoMercy.Api.Controllers.V1;
using NoMercy.Database;
using NoMercy.Service;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;

namespace NoMercy.Tests.Api;

/// <summary>
/// What the cast proxy forwards to a TV: which credential, which paths, and what it
/// writes to the log. The TV is a stub, so nothing leaves the process.
/// </summary>
[Trait("Category", "Integration")]
public class CastProxyForwardRulesTests : IClassFixture<NoMercyApiFactory>
{
    private const string TvAddress = "203.0.113.20";
    private const string UserToken = "placeholder-user-token";
    private const string CapableInfo = """{"auth":["tv-control-token"]}""";
    private const string OldInfo = """{"api_version":"1.0"}""";

    private readonly NoMercyApiFactory _factory;

    public CastProxyForwardRulesTests(NoMercyApiFactory factory)
    {
        _factory = factory;
    }

    private sealed class StubTv : HttpMessageHandler
    {
        public string Info { get; set; } = OldInfo;
        public HttpStatusCode InfoStatus { get; set; } = HttpStatusCode.OK;
        public bool InfoUnreachable { get; set; }
        public HttpStatusCode ForwardStatus { get; set; } = HttpStatusCode.OK;
        public string ForwardBody { get; set; } = "{}";
        public ConcurrentQueue<(Uri Uri, string? Authorization)> Forwards { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            if (request.RequestUri!.AbsolutePath == "/v1/info")
            {
                if (InfoUnreachable)
                    throw new HttpRequestException("placeholder: TV unreachable");
                return Task.FromResult(
                    new HttpResponseMessage(InfoStatus) { Content = new StringContent(Info) }
                );
            }

            Forwards.Enqueue((request.RequestUri, request.Headers.Authorization?.ToString()));
            return Task.FromResult(
                new HttpResponseMessage(ForwardStatus) { Content = new StringContent(ForwardBody) }
            );
        }
    }

    private sealed class StubClientFactory(StubTv tv) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(tv, disposeHandler: false);
    }

    private sealed class CapturingLogger : ILogger<CastProxyController>
    {
        public ConcurrentQueue<string> Lines { get; } = new();

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) => Lines.Enqueue(formatter(state, exception));
    }

    private WebApplicationFactory<Startup> Server(StubTv tv, CapturingLogger? log = null) =>
        _factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<IHttpClientFactory>(new StubClientFactory(tv));
                if (log is not null)
                    services.AddSingleton<ILogger<CastProxyController>>(log);
            })
        );

    private static HttpClient Caller(WebApplicationFactory<Startup> server)
    {
        HttpClient client = server.CreateClient().AsAuthenticated();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            UserToken
        );
        return client;
    }

    private static async Task<string> SeedTvAsync()
    {
        string deviceId = "cast-forward-" + Guid.NewGuid().ToString("N");
        await using MediaContext db = new();
        db.Devices.Add(
            new()
            {
                Id = Ulid.NewUlid(),
                DeviceId = deviceId,
                Fingerprint = "fp-" + Guid.NewGuid().ToString("N"),
                Type = "tv",
                Name = "Placeholder TV",
                OwnerUserId = TestAuthHandler.DefaultUserId,
                LanIp = TvAddress,
            }
        );
        await db.SaveChangesAsync();
        return deviceId;
    }

    [Theory]
    [InlineData(OldInfo, HttpStatusCode.OK, false)]
    [InlineData("""{"auth":[]}""", HttpStatusCode.OK, false)]
    [InlineData("not json", HttpStatusCode.OK, false)]
    [InlineData(CapableInfo, HttpStatusCode.InternalServerError, false)]
    [InlineData(CapableInfo, HttpStatusCode.OK, true)]
    public async Task Proxy_KnownCapableTvThatNoLongerShowsIt_Answers503AndForwardsNothing(
        string laterInfo,
        HttpStatusCode laterStatus,
        bool unreachable
    )
    {
        string deviceId = await SeedTvAsync();
        StubTv tv = new() { Info = CapableInfo };
        using WebApplicationFactory<Startup> server = Server(tv);
        HttpClient caller = Caller(server);
        await caller.GetAsync($"/api/v1/cast/{deviceId}/v1/session");
        tv.Forwards.Clear();
        tv.Info = laterInfo;
        tv.InfoStatus = laterStatus;
        tv.InfoUnreachable = unreachable;

        HttpResponseMessage response = await caller.GetAsync($"/api/v1/cast/{deviceId}/v1/session");

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await response.Content.ReadAsStringAsync()).Should().Contain("control token");
        tv.Forwards.Should().BeEmpty();
    }

    [Fact]
    public async Task Proxy_KnownCapableTvAfterARestart_Answers503AndForwardsNothing()
    {
        string deviceId = await SeedTvAsync();
        StubTv before = new() { Info = CapableInfo };
        using (WebApplicationFactory<Startup> first = Server(before))
            await Caller(first).GetAsync($"/api/v1/cast/{deviceId}/v1/session");
        StubTv after = new() { Info = OldInfo };
        using WebApplicationFactory<Startup> restarted = Server(after);

        HttpResponseMessage response = await Caller(restarted)
            .GetAsync($"/api/v1/cast/{deviceId}/v1/session");

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        after.Forwards.Should().BeEmpty();
    }

    [Fact]
    public async Task Proxy_CapableTv_ForwardsAControlTokenInsteadOfTheUserToken()
    {
        string deviceId = await SeedTvAsync();
        StubTv tv = new() { Info = CapableInfo };
        using WebApplicationFactory<Startup> server = Server(tv);

        await Caller(server).GetAsync($"/api/v1/cast/{deviceId}/v1/session");

        tv.Forwards.Should()
            .ContainSingle()
            .Which.Authorization.Should()
            .StartWith("Bearer ")
            .And.NotContain(UserToken);
    }

    [Fact]
    public async Task Proxy_TvThatNeverAnnouncedTheCapability_ForwardsTheUserToken()
    {
        string deviceId = await SeedTvAsync();
        StubTv tv = new() { Info = OldInfo };
        using WebApplicationFactory<Startup> server = Server(tv);
        HttpClient caller = Caller(server);

        await caller.GetAsync($"/api/v1/cast/{deviceId}/v1/session");
        HttpResponseMessage second = await caller.GetAsync($"/api/v1/cast/{deviceId}/v1/session");

        second.StatusCode.Should().Be(HttpStatusCode.OK);
        tv.Forwards.Select(f => f.Authorization)
            .Should()
            .Equal($"Bearer {UserToken}", $"Bearer {UserToken}");
    }

    // cast-behavior 47: a TV that refuses must leave its reason in the server log, with no token.
    [Theory]
    [InlineData(CapableInfo, "token_expired", "token_expired", "control token")]
    [InlineData(OldInfo, "claim_rejected", "claim_rejected", "caller bearer")]
    [InlineData(OldInfo, "header.payload.signature", "not stated", "caller bearer")]
    public async Task Proxy_TvRefusesTheCredential_LogsTheReasonWithoutAToken(
        string info,
        string sentReason,
        string loggedReason,
        string credential
    )
    {
        string deviceId = await SeedTvAsync();
        StubTv tv = new()
        {
            Info = info,
            ForwardStatus = HttpStatusCode.Unauthorized,
            ForwardBody =
                $$$"""{"type":"/errors/auth","status":401,"params":{"reason":"{{{sentReason}}}","tvEnv":"-dev"}}""",
        };
        CapturingLogger log = new();
        using WebApplicationFactory<Startup> server = Server(tv, log);

        HttpResponseMessage response = await Caller(server)
            .GetAsync($"/api/v1/cast/{deviceId}/v1/session");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await response.Content.ReadAsStringAsync()).Should().Be(tv.ForwardBody);
        string forwarded = tv.Forwards.Single().Authorization!["Bearer ".Length..];
        log.Lines.Should()
            .ContainSingle(line => line.Contains("refused"))
            .Which.Should()
            .Contain($"reason={loggedReason}")
            .And.Contain("tvEnv=-dev")
            .And.Contain($"credential={credential}")
            .And.Contain("401");
        log.Lines.Should()
            .NotContain(line =>
                line.Contains(forwarded) || line.Contains("header.payload.signature")
            );
    }

    [Theory]
    [InlineData("status")]
    [InlineData("v2/session")]
    [InlineData("v1x/session")]
    [InlineData("v1")]
    [InlineData("api/v1/session")]
    [InlineData("v1/..%2Fstatus")]
    [InlineData("v1/%2E%2E%2Fstatus")]
    [InlineData("v1/session%3Fkey=value")]
    [InlineData("v1/session%23part")]
    public async Task Proxy_PathOutsideV1_IsRefusedAndForwardsNothing(string path)
    {
        string deviceId = await SeedTvAsync();
        StubTv tv = new();
        using WebApplicationFactory<Startup> server = Server(tv);

        HttpResponseMessage response = await Caller(server)
            .GetAsync($"/api/v1/cast/{deviceId}/{path}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        tv.Forwards.Should().BeEmpty();
    }

    [Theory]
    [InlineData("v1/session?key=placeholder-query-value")]
    [InlineData("v1/session%3Fkey=placeholder-query-value")]
    public async Task Proxy_RequestWithAQuery_LogsNoQuery(string path)
    {
        string deviceId = await SeedTvAsync();
        StubTv tv = new();
        CapturingLogger log = new();
        using WebApplicationFactory<Startup> server = Server(tv, log);

        await Caller(server).GetAsync($"/api/v1/cast/{deviceId}/{path}");

        log.Lines.Should().NotBeEmpty();
        log.Lines.Should().NotContain(line => line.Contains("placeholder-query-value"));
    }

    [Fact]
    public async Task Proxy_RequestWithAQuery_StillForwardsTheQuery()
    {
        string deviceId = await SeedTvAsync();
        StubTv tv = new();
        using WebApplicationFactory<Startup> server = Server(tv);

        await Caller(server).GetAsync($"/api/v1/cast/{deviceId}/v1/session?key=value");

        tv.Forwards.Should().ContainSingle().Which.Uri.Query.Should().Be("?key=value");
    }
}
