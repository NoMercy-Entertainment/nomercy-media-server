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
using Newtonsoft.Json.Linq;
using NoMercy.Database;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;

namespace NoMercy.Tests.Api.Devices;

/// <summary>GET /api/v1/devices carries the signs of the old device list, for the caller's devices only.</summary>
[Trait("Category", "Authorization")]
public sealed class DevicesListSignsTests(NoMercyApiFactory factory)
    : IClassFixture<NoMercyApiFactory>
{
    private static async Task<(string DeviceId, string Fingerprint)> SeedListedDevice(Guid owner)
    {
        string deviceId = "signs-" + Guid.NewGuid().ToString("N");
        string fingerprint = "fingerprint-" + Guid.NewGuid().ToString("N");
        await using MediaContext context = new();
        context.Devices.Add(
            new()
            {
                DeviceId = deviceId,
                Fingerprint = fingerprint,
                Type = "tv",
                Name = "Placeholder TV",
                OwnerUserId = owner,
            }
        );
        await context.SaveChangesAsync();

        return (deviceId, fingerprint);
    }

    private static async Task<JArray> List(HttpClient client)
    {
        HttpResponseMessage response = await client.GetAsync("/api/v1/devices");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return JArray.Parse(await response.Content.ReadAsStringAsync());
    }

    private static JToken? Find(JArray list, string deviceId) =>
        list.FirstOrDefault(device => device.Value<string>("id") == deviceId);

    [Fact]
    public async Task List_CarriesTheFiveSignsOfTheOldList()
    {
        (string deviceId, string fingerprint) = await SeedListedDevice(
            TestAuthHandler.DefaultUserId
        );

        JToken? device = Find(await List(factory.CreateClient().AsAuthenticated()), deviceId);

        Assert.NotNull(device);
        Assert.Equal(fingerprint, device.Value<string>("fingerprint"));
        Assert.True(device.Value<bool>("isRegisteredClient"));
        Assert.False(device.Value<bool>("foreground"));
        Assert.False(device.Value<bool>("screenOn"));
        Assert.False(device.Value<bool>("castReachable"));
    }

    [Fact]
    public async Task List_NeverShowsAnotherUsersDeviceOrItsFingerprint()
    {
        (string deviceId, string fingerprint) = await SeedListedDevice(
            TestAuthHandler.DefaultUserId
        );

        JArray others = await List(factory.CreateClient().AsSecondaryUser());

        Assert.Null(Find(others, deviceId));
        Assert.DoesNotContain(fingerprint, others.ToString());
    }
}
