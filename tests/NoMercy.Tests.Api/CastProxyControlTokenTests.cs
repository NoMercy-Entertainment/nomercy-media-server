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
using Microsoft.AspNetCore.Http;
using Moq;
using NoMercy.Api.Controllers.V1;
using NoMercyQueue.Core.Interfaces;
using Xunit;

namespace NoMercy.Tests.Api;

/// <summary>
/// The proxy sends a TV that advertises "tv-control-token" a freshly minted control
/// token or nothing. A TV that never advertised it keeps getting the user bearer.
/// </summary>
[Trait("Category", "Unit")]
public class CastProxyControlTokenTests
{
    private const string Host = "203.0.113.20";
    private const int Port = 7626;
    private const string Fingerprint = "placeholder-fingerprint";

    private sealed class StubHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        public List<Uri> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Requests.Add(request.RequestUri!);
            return Task.FromResult(
                new HttpResponseMessage(status) { Content = new StringContent(body) }
            );
        }
    }

    private sealed class ThrowingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        ) => throw new HttpRequestException("placeholder: TV unreachable");
    }

    private static HttpContext UserContext()
    {
        DefaultHttpContext context = new();
        context.Request.Method = "POST";
        context.Request.Headers.Authorization = "Bearer user-keycloak-token";
        context.Connection.RemoteIpAddress = IPAddress.Parse("198.51.100.7");
        return context;
    }

    private static Task<CastProxyController.TvCredential> Resolve(
        HttpClient client,
        Func<string?> mint,
        Mock<IConfigurationStore>? store = null,
        string? fingerprint = Fingerprint
    ) =>
        CastProxyController.ResolveCredentialAsync(
            client,
            Host,
            Port,
            fingerprint,
            (store ?? new Mock<IConfigurationStore>()).Object,
            mint
        );

    [Fact]
    public async Task CapableTv_GetsAControlToken_NotTheUserBearer()
    {
        StubHandler handler = new(
            HttpStatusCode.OK,
            """{"api_version":"1.0","auth":["bearer","tv-control-token"]}"""
        );
        using HttpClient client = new(handler);

        CastProxyController.TvCredential credential = await Resolve(
            client,
            () => "minted-control-token"
        );
        using HttpRequestMessage forward = CastProxyController.BuildForward(
            UserContext(),
            $"http://{Host}:{Port}/v1/launch",
            credential.ControlToken
        );

        Assert.False(credential.Refused);
        Assert.Equal(new Uri($"http://{Host}:{Port}/v1/info"), Assert.Single(handler.Requests));
        Assert.Equal("Bearer minted-control-token", forward.Headers.Authorization!.ToString());
        Assert.DoesNotContain("user-keycloak-token", forward.Headers.Authorization!.ToString());
    }

    [Theory]
    [InlineData("""{"api_version":"1.0"}""")]
    [InlineData("""{"api_version":"1.0","auth":["bearer"]}""")]
    [InlineData("""{"auth":"tv-control-token"}""")]
    [InlineData("not json")]
    public async Task TvWithoutTheCapability_StillGetsTheUserBearer_AndNothingIsMinted(string info)
    {
        using HttpClient client = new(new StubHandler(HttpStatusCode.OK, info));
        Mock<IConfigurationStore> store = new();
        int minted = 0;

        CastProxyController.TvCredential credential = await Resolve(
            client,
            () =>
            {
                minted++;
                return "minted-control-token";
            },
            store
        );
        using HttpRequestMessage forward = CastProxyController.BuildForward(
            UserContext(),
            $"http://{Host}:{Port}/v1/launch",
            credential.ControlToken
        );

        Assert.False(credential.Refused);
        Assert.Equal(0, minted);
        Assert.Equal("Bearer user-keycloak-token", forward.Headers.Authorization!.ToString());
        store.Verify(
            s => s.SetValueAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Guid?>()),
            Times.Never
        );
    }

    [Fact]
    public async Task TvThatAnswersInfoWithAnError_StillGetsTheUserBearer()
    {
        using HttpClient client = new(
            new StubHandler(HttpStatusCode.NotFound, """{"auth":["tv-control-token"]}""")
        );

        CastProxyController.TvCredential credential = await Resolve(
            client,
            () => "minted-control-token"
        );

        Assert.Equal(new CastProxyController.TvCredential(false, null), credential);
    }

    [Fact]
    public async Task TvThatCannotBeProbed_StillGetsTheUserBearer()
    {
        using HttpClient client = new(new ThrowingHandler());

        CastProxyController.TvCredential credential = await Resolve(
            client,
            () => "minted-control-token"
        );

        Assert.Equal(new CastProxyController.TvCredential(false, null), credential);
    }

    [Theory]
    [InlineData(Fingerprint)]
    [InlineData(null)]
    public async Task CapableTv_WithNoTokenToMint_IsRefused(string? fingerprint)
    {
        using HttpClient client = new(
            new StubHandler(HttpStatusCode.OK, """{"auth":["tv-control-token"]}""")
        );

        CastProxyController.TvCredential credential = await Resolve(
            client,
            () => null,
            fingerprint: fingerprint
        );

        Assert.True(credential.Refused);
    }

    [Fact]
    public async Task CapableTv_WhenTheMintThrows_IsRefusedAndStillRemembered()
    {
        using HttpClient client = new(
            new StubHandler(HttpStatusCode.OK, """{"auth":["tv-control-token"]}""")
        );
        Mock<IConfigurationStore> store = new();

        CastProxyController.TvCredential credential = await Resolve(
            client,
            () => throw new System.Security.Cryptography.CryptographicException("planted"),
            store
        );

        Assert.True(credential.Refused);
        store.Verify(
            s =>
                s.SetValueAsync(
                    "cast_control_capable_tv:PLACEHOLDER-FINGERPRINT",
                    It.IsAny<string>(),
                    It.IsAny<Guid?>()
                ),
            Times.Once
        );
    }
}
