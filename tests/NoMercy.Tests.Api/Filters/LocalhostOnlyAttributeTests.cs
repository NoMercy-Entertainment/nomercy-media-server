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
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using NoMercy.Api.Filters;
using NoMercy.Networking.Http;
using Xunit;

namespace NoMercy.Tests.Api.Filters;

[Trait("Category", "Unit")]
public class LocalhostOnlyAttributeTests
{
    [Fact]
    public void OnAuthorization_LoopbackIp_AllowsRequest()
    {
        LocalhostOnlyAttribute attribute = new();
        AuthorizationFilterContext context = CreateContext(IPAddress.Loopback);

        attribute.OnAuthorization(context);

        Assert.Null(context.Result);
    }

    [Fact]
    public void OnAuthorization_IPv6Loopback_AllowsRequest()
    {
        LocalhostOnlyAttribute attribute = new();
        AuthorizationFilterContext context = CreateContext(IPAddress.IPv6Loopback);

        attribute.OnAuthorization(context);

        Assert.Null(context.Result);
    }

    [Fact]
    public void OnAuthorization_RemoteIp_BlocksRequest()
    {
        LocalhostOnlyAttribute attribute = new();
        AuthorizationFilterContext context = CreateContext(IPAddress.Parse("192.168.1.100"));

        attribute.OnAuthorization(context);

        Assert.NotNull(context.Result);
        JsonResult jsonResult = Assert.IsType<JsonResult>(context.Result);
        Assert.Equal(403, jsonResult.StatusCode);
    }

    [Fact]
    public void OnAuthorization_NullRemoteIp_AllowsRequest()
    {
        // Null remote IP happens with named pipes, IPC, and in-process test hosts.
        LocalhostOnlyAttribute attribute = new();
        AuthorizationFilterContext context = CreateContext(null);

        attribute.OnAuthorization(context);

        Assert.Null(context.Result);
    }

    [Fact]
    public void OnAuthorization_LoopbackThroughRelay_BlocksRequest()
    {
        // cloudflared terminates the tunnel locally and connects from 127.0.0.1,
        // so without the forwarded-header check the management API would be
        // reachable by anyone on the internet.
        LocalhostOnlyAttribute attribute = new();
        AuthorizationFilterContext context = CreateContext(
            IPAddress.Loopback,
            ("CF-Connecting-IP", "203.0.113.99")
        );

        attribute.OnAuthorization(context);

        Assert.NotNull(context.Result);
        JsonResult jsonResult = Assert.IsType<JsonResult>(context.Result);
        Assert.Equal(403, jsonResult.StatusCode);
    }

    [Theory]
    [InlineData("https://example.org")]
    [InlineData("https://localhost:7626")]
    [InlineData("null")]
    [InlineData("")]
    public void OnAuthorization_OriginHeader_BlocksRequest(string origin)
    {
        AuthorizationFilterContext context = CreateContext(IPAddress.Loopback, ("Origin", origin));

        new LocalhostOnlyAttribute().OnAuthorization(context);

        context.Result.Should().BeOfType<JsonResult>().Which.StatusCode.Should().Be(403);
    }

    [Theory]
    [InlineData("example.org")]
    [InlineData("example.org:7626")]
    [InlineData("localhost.example.org")]
    [InlineData("127.0.0.1.example.org")]
    [InlineData("192.0.2.10:7626")]
    [InlineData("[2001:db8::1]:7626")]
    [InlineData("")]
    public void OnAuthorization_NonLoopbackHost_BlocksRequest(string host)
    {
        AuthorizationFilterContext context = CreateContext(IPAddress.Loopback, ("Host", host));

        new LocalhostOnlyAttribute().OnAuthorization(context);

        context.Result.Should().BeOfType<JsonResult>().Which.StatusCode.Should().Be(403);
    }

    [Theory]
    [InlineData("localhost")]
    [InlineData("LocalHost:7626")]
    [InlineData("127.0.0.1")]
    [InlineData("127.0.0.1:7626")]
    [InlineData("[::1]")]
    [InlineData("[::1]:7627")]
    public void OnAuthorization_LoopbackHost_AllowsRequest(string host)
    {
        AuthorizationFilterContext context = CreateContext(IPAddress.Loopback, ("Host", host));

        new LocalhostOnlyAttribute().OnAuthorization(context);

        context.Result.Should().BeNull();
    }

    [Theory]
    [InlineData("X-Forwarded-For", "203.0.113.7")]
    [InlineData("X-Real-IP", "203.0.113.7")]
    [InlineData("CF-Connecting-IP", "203.0.113.7")]
    [InlineData("Forwarded", "for=203.0.113.7")]
    [InlineData("Via", "1.1 relay")]
    public void OnAuthorization_ForwardingHeader_BlocksRequest(string name, string value)
    {
        AuthorizationFilterContext context = CreateContext(IPAddress.Loopback, (name, value));

        new LocalhostOnlyAttribute().OnAuthorization(context);

        context.Result.Should().BeOfType<JsonResult>().Which.StatusCode.Should().Be(403);
    }

    [Theory]
    [InlineData("X-Forwarded-For", "203.0.113.7")]
    [InlineData("X-Real-IP", "203.0.113.7")]
    [InlineData("CF-Connecting-IP", "203.0.113.7")]
    [InlineData("Forwarded", "for=203.0.113.7")]
    [InlineData("Via", "1.1 relay")]
    public void OnAuthorization_ForwardingHeaderOutsideTrustedProxyList_BlocksRequest(
        string name,
        string value
    )
    {
        IReadOnlyList<IpRange> previous = ClientIpResolver.TrustedProxies;
        ClientIpResolver.TrustedProxies = [new IpRange(IPAddress.Parse("192.0.2.0"), 24)];

        try
        {
            AuthorizationFilterContext context = CreateContext(IPAddress.Loopback, (name, value));

            new LocalhostOnlyAttribute().OnAuthorization(context);

            context.Result.Should().BeOfType<JsonResult>().Which.StatusCode.Should().Be(403);
        }
        finally
        {
            ClientIpResolver.TrustedProxies = previous;
        }
    }

    [Fact]
    public void OnAuthorization_NullRemoteIpWithWebHeaders_AllowsRequest()
    {
        AuthorizationFilterContext context = CreateContext(
            null,
            ("Host", "nomercy-ipc"),
            ("Origin", "https://example.org"),
            ("Via", "1.1 relay")
        );

        new LocalhostOnlyAttribute().OnAuthorization(context);

        context.Result.Should().BeNull();
    }

    private static AuthorizationFilterContext CreateContext(
        IPAddress? remoteIp,
        params (string Name, string Value)[] headers
    )
    {
        DefaultHttpContext httpContext = new() { Connection = { RemoteIpAddress = remoteIp } };
        httpContext.Request.Headers.Host = "localhost:7626";

        foreach ((string name, string value) in headers)
            httpContext.Request.Headers[name] = value;

        ActionContext actionContext = new(httpContext, new(), new());

        return new(actionContext, []);
    }
}
