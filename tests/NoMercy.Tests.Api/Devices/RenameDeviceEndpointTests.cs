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
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using Newtonsoft.Json.Linq;
using NoMercy.Database;
using NoMercy.Database.Models.Users;
using NoMercy.Realtime;
using NoMercy.Realtime.Devices;
using NoMercy.Service;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;

namespace NoMercy.Tests.Api.Devices;

[Trait("Category", "Authorization")]
public sealed class RenameDeviceEndpointTests(NoMercyApiFactory factory)
    : IClassFixture<NoMercyApiFactory>
{
    private static readonly Guid Owner = TestAuthHandler.DefaultUserId;

    private static string Url(string deviceId) => $"/api/v1/devices/{deviceId}/rename";

    private static StringContent Body(string? name) =>
        new(new JObject { ["name"] = name }.ToString(), Encoding.UTF8, "application/json");

    private static async Task<string> SeedDevice(Guid owner)
    {
        string deviceId = "rename-" + Guid.NewGuid().ToString("N");
        await using MediaContext context = new();
        context.Devices.Add(
            new()
            {
                DeviceId = deviceId,
                Type = "tv",
                Name = "Placeholder TV",
                OwnerUserId = owner,
            }
        );
        await context.SaveChangesAsync();

        return deviceId;
    }

    private static async Task<string?> CustomNameOf(string deviceId)
    {
        await using MediaContext context = new();

        return await context
            .Devices.Where(row => row.DeviceId == deviceId)
            .Select(row => row.CustomName)
            .SingleAsync();
    }

    [Fact]
    public async Task Rename_OwnDevice_StoresTheTrimmedCustomName()
    {
        string deviceId = await SeedDevice(Owner);

        HttpResponseMessage response = await factory
            .CreateClient()
            .AsAuthenticated()
            .PostAsync(Url(deviceId), Body("  Bedroom TV  "));

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await CustomNameOf(deviceId)).Should().Be("Bedroom TV");
    }

    [Fact]
    public async Task Rename_EmptyName_ClearsTheCustomName()
    {
        string deviceId = await SeedDevice(Owner);
        HttpClient client = factory.CreateClient().AsAuthenticated();
        await client.PostAsync(Url(deviceId), Body("Bedroom TV"));

        HttpResponseMessage response = await client.PostAsync(Url(deviceId), Body("  "));

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await CustomNameOf(deviceId)).Should().BeNull();
    }

    [Fact]
    public async Task Rename_DeviceOfAnotherUser_ReturnsNotFoundAndKeepsTheName()
    {
        string deviceId = await SeedDevice(Owner);

        HttpResponseMessage response = await factory
            .CreateClient()
            .AsSecondaryUser()
            .PostAsync(Url(deviceId), Body("Stolen"));

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await CustomNameOf(deviceId)).Should().BeNull();
    }

    [Fact]
    public async Task Rename_NameOverTheLimit_ReturnsBadRequest()
    {
        string deviceId = await SeedDevice(Owner);

        HttpResponseMessage response = await factory
            .CreateClient()
            .AsAuthenticated()
            .PostAsync(Url(deviceId), Body(new string('x', 256)));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Rename_Unauthenticated_ReturnsUnauthorized()
    {
        HttpResponseMessage response = await factory
            .CreateClient()
            .AsUnauthenticated()
            .PostAsync(Url("any"), Body("x"));

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Rename_TellsTheOwnerOnRealtimeThatTheListChanged()
    {
        Mock<IRealtimePublisher> realtime = new();
        using WebApplicationFactory<Startup> host = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IRealtimePublisher>();
                services.AddSingleton(realtime.Object);
            })
        );
        string deviceId = await SeedDevice(Owner);

        await host.CreateClient().AsAuthenticated().PostAsync(Url(deviceId), Body("Den TV"));

        realtime.Verify(
            publisher => publisher.ToUser(Owner, DeviceEvents.ListChanged, null),
            Times.Once
        );
    }
}
