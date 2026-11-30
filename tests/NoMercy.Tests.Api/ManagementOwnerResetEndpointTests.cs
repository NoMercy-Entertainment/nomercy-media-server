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
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Newtonsoft.Json.Linq;
using NoMercy.Service;
using NoMercy.Setup.Auth;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;

namespace NoMercy.Tests.Api;

[Trait("Category", "Integration")]
public sealed class ManagementOwnerResetEndpointTests(NoMercyApiFactory factory)
    : IClassFixture<NoMercyApiFactory>
{
    [Fact]
    public async Task OwnerReset_OverTheManagementTransport_OpensTheAllowance()
    {
        OwnerResetAllowance allowance = new();
        HttpClient client = ClientWith(allowance, out _);

        HttpResponseMessage response = await client.PostAsync("/manage/owner/reset", null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        JObject body = JObject.Parse(await response.Content.ReadAsStringAsync());
        body.Value<string>("status").Should().Be("ok");
        body.Value<DateTime>("expires_at").Should().BeAfter(DateTime.UtcNow);
        allowance.TryConsume().Should().BeTrue();
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    [InlineData("192.0.2.10")]
    public async Task OwnerReset_OverTcp_IsRefusedAndOpensNothing(string remoteAddress)
    {
        OwnerResetAllowance allowance = new();
        ClientWith(allowance, out TestServer server);

        HttpContext context = await server.SendAsync(request =>
        {
            request.Connection.RemoteIpAddress = IPAddress.Parse(remoteAddress);
            request.Request.Method = HttpMethods.Post;
            request.Request.Path = "/manage/owner/reset";
        });

        context.Response.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        allowance.TryConsume().Should().BeFalse();
    }

    private HttpClient ClientWith(OwnerResetAllowance allowance, out TestServer server)
    {
        WebApplicationFactory<Startup> configured = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<OwnerResetAllowance>();
                services.AddSingleton(allowance);
            })
        );
        server = configured.Server;
        return configured.CreateClient();
    }
}
