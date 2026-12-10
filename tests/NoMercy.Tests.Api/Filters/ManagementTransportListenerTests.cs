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
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json.Linq;
using NoMercy.Api.Filters;
using NoMercy.Networking.Discovery;
using Xunit;

namespace NoMercy.Tests.Api.Filters;

[Trait("Category", "Integration")]
public sealed class ManagementTransportListenerTests
{
    [Theory]
    [InlineData("GET")]
    [InlineData("POST")]
    public async Task Request_OverLoopbackTcp_IsRefused(string method)
    {
        await using ProbeHost host = await ProbeHost.StartAsync();
        using HttpClient client = new() { BaseAddress = host.TcpAddress };
        using HttpRequestMessage request = new(new HttpMethod(method), "/management-probe");

        using HttpResponseMessage response = await client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        JObject body = JObject.Parse(await response.Content.ReadAsStringAsync());
        body.Value<string>("status").Should().Be("error");
        body.Value<string>("message").Should().NotBeNullOrWhiteSpace();
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("POST")]
    public async Task Request_OverTheManagementPipeOrSocket_IsAllowed(string method)
    {
        await using ProbeHost host = await ProbeHost.StartAsync();
        using IpcClient client = new(host.IpcName);
        using HttpRequestMessage request = new(
            new HttpMethod(method),
            "http://nomercy-ipc/management-probe"
        );

        using HttpResponseMessage response = await client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private sealed class ProbeHost : IAsyncDisposable
    {
        private readonly WebApplication _app;

        private ProbeHost(WebApplication app, Uri tcpAddress, string ipcName)
        {
            _app = app;
            TcpAddress = tcpAddress;
            IpcName = ipcName;
        }

        public Uri TcpAddress { get; }

        public string IpcName { get; }

        public static async Task<ProbeHost> StartAsync()
        {
            string unique = $"nm-{Guid.NewGuid():N}";
            string socketPath = Path.Combine(Path.GetTempPath(), $"{unique}.sock");

            WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
            builder
                .Services.AddControllers()
                .AddApplicationPart(typeof(ManagementProbeController).Assembly)
                .AddNewtonsoftJson();
            builder.WebHost.ConfigureKestrel(kestrel =>
            {
                kestrel.Listen(IPAddress.Loopback, 0);
                if (OperatingSystem.IsWindows())
                    kestrel.ListenManagementPipe(unique);
                else
                    kestrel.ListenManagementSocket(socketPath);
            });

            WebApplication app = builder.Build();
            app.MapControllers();
            await app.StartAsync();

            string tcpAddress = app
                .Services.GetRequiredService<IServer>()
                .Features.Get<IServerAddressesFeature>()!
                .Addresses.Single(address => address.StartsWith("http://127.0.0.1:"));

            return new(
                app,
                new(tcpAddress),
                OperatingSystem.IsWindows() switch
                {
                    true => unique,
                    false => socketPath,
                }
            );
        }

        public async ValueTask DisposeAsync()
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
        }
    }
}

[ApiController]
[Route("management-probe")]
[LocalManagementOnly]
public sealed class ManagementProbeController : ControllerBase
{
    [HttpGet]
    [HttpPost]
    public IActionResult Probe() => Ok();
}
