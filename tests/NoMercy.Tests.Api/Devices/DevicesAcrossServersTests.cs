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
using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Newtonsoft.Json.Linq;
using NoMercy.NmSystem.Auth;
using NoMercy.Realtime;
using NoMercy.Realtime.Devices;
using NoMercy.Realtime.Rooms;
using NoMercy.Service;
using NoMercy.Service.Devices;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;

namespace NoMercy.Tests.Api.Devices;

/// <summary>A device that says hello on /realtime is reported to the account, and the device list
/// of a user holds the devices the account knows on their other servers.</summary>
[Trait("Category", "Integration")]
public sealed class DevicesAcrossServersTests(NoMercyApiFactory factory)
    : IClassFixture<NoMercyApiFactory>
{
    private const string DeviceId = "device-across-1";

    private const string AccountList = """
        {"data":[{"deviceId":"remote-tv","name":"Attic TV","kind":"tv","kinds":["video"],
        "lan":{"ip":"192.0.2.20","port":7700},"online":true,"lastSeen":"2026-12-14T10:00:00Z",
        "server":{"id":"server-2","name":"Second server","online":true}}]}
        """;

    private sealed class Account : HttpMessageHandler
    {
        public TaskCompletionSource<string> Reported { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken ct
        )
        {
            if (request.Method == HttpMethod.Post)
                Reported.TrySetResult(await request.Content!.ReadAsStringAsync(ct));

            string reply = request.Method.Method switch
            {
                "POST" => """{"data":{"accepted":1,"refused":[]}}""",
                _ => AccountList,
            };
            return new(HttpStatusCode.OK)
            {
                Content = new StringContent(reply, Encoding.UTF8, "application/json"),
            };
        }
    }

    private sealed class AccountFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private WebApplicationFactory<Startup> WithAccount(Account account)
    {
        AuthTokenStore serverToken = new();
        serverToken.SetAccessToken("server-token");
        RealtimeOptions fast = new()
        {
            DeviceUplink = new() { Debounce = TimeSpan.FromMilliseconds(50) },
        };

        return factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.Replace(ServiceDescriptor.Singleton(fast));
                services.Replace(
                    ServiceDescriptor.Singleton<IAccountDevices>(
                        new AccountDevicesClient(new AccountFactory(account), serverToken)
                    )
                );
            })
        );
    }

    private static string Hello() =>
        new JObject
        {
            ["topic"] = RoomNames.Device(DeviceId),
            ["event"] = DeviceEvents.Hello,
            ["payload"] = JObject.Parse(
                """
                {"name":"Placeholder TV","kind":"tv","app":{"platform":"android-tv","version":"1.0.0"},
                "lan":{"ip":"192.0.2.10","port":7700},"capabilities":{"kinds":["music","video"]}}
                """
            ),
        }.ToString();

    [Fact]
    public async Task AHelloOnRealtime_IsReportedToTheAccountWithItsOwnerAndKinds()
    {
        Account account = new();
        await using HubConnection hub = await HubTestConnection.ConnectAsync(
            WithAccount(account),
            $"/realtime?client_id={DeviceId}"
        );

        await hub.InvokeAsync<string>("Send", Hello());
        string body = await account.Reported.Task.WaitAsync(TimeSpan.FromSeconds(10));

        JObject row = (JObject)JObject.Parse(body)["devices"]!
            .Single(d => d["deviceId"]!.Value<string>() == DeviceId);
        row["userId"]!.Value<string>().Should().Be(TestAuthHandler.DefaultUserId.ToString());
        row["kinds"]!.Values<string>().Should().Equal("music", "video");
        row["online"]!.Value<bool>().Should().BeTrue();
    }

    [Fact]
    public async Task TheDeviceList_HoldsADeviceOfTheUsersOtherServerWithThatServer()
    {
        HttpClient client = WithAccount(new Account()).CreateClient().AsAuthenticated();
        client.DefaultRequestHeaders.Authorization = new("Bearer", "user-token");

        HttpResponseMessage response = await client.GetAsync("/api/v1/devices?for=video");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.Contains("Remote-Devices").Should().BeFalse();
        JToken remote = JArray
            .Parse(await response.Content.ReadAsStringAsync())
            .Single(d => d["id"]!.Value<string>() == "remote-tv");
        remote["server"]!["id"]!.Value<string>().Should().Be("server-2");
    }
}
