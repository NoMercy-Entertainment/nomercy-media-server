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
using NoMercy.Tests.Api.Infrastructure;
using Xunit;

namespace NoMercy.Tests.Api.Authorization;

[Trait("Category", "Authorization")]
public sealed class UnregisteredCallerServerInfoRightTests(NoMercyApiFactory factory)
    : IClassFixture<NoMercyApiFactory>
{
    private HttpClient AsUnregistered()
    {
        HttpClient client = factory.CreateClient().AsAuthenticated();
        client.DefaultRequestHeaders.Add(
            TestAuthDefaults.TestUserIdHeader,
            Guid.NewGuid().ToString()
        );

        return client;
    }

    [Fact]
    public async Task DeviceList_ForACallerTheServerNeverRegistered_IsRefusedBeforeTheAction()
    {
        HttpResponseMessage response = await AsUnregistered().GetAsync("/api/v1/devices");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task NotificationSettings_ForACallerTheServerNeverRegistered_AreRefusedBeforeTheAction()
    {
        HttpResponseMessage response = await AsUnregistered()
            .PatchAsync(
                "/api/v1/dashboard/users/notifications",
                new StringContent("{}", Encoding.UTF8, "application/json")
            );

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
