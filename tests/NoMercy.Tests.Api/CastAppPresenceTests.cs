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

using Microsoft.AspNetCore.SignalR;
using Moq;
using NoMercy.Api.Hubs;
using NoMercy.Api.Services.Cast;
using NoMercy.Api.WebSockets;
using NoMercy.Data.Repositories;
using NoMercy.Database.Queries.Devices;
using NoMercy.Networking.Discovery;
using NoMercy.Tests.Api.Security;
using NoMercy.Tests.Database.Queries;
using Xunit;

namespace NoMercy.Tests.Api;

[Trait("Category", "Unit")]
public class CastAppPresenceTests
{
    private static readonly DateTime Now = new(2026, 1, 10, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void HasApp_AppOnTheBusToday_IsTrue() =>
        CastAppPresence.HasApp(Now.AddHours(-3), Now).Should().BeTrue();

    // The app was removed from this TV days ago.
    [Fact]
    public void HasApp_AppLastOnTheBusDaysAgo_IsFalse() =>
        CastAppPresence.HasApp(Now.AddDays(-5), Now).Should().BeFalse();

    // A TV seen only on the hubs (the web receiver joins them under the TV's id) has no app record.
    [Fact]
    public void HasApp_NeverOnTheBus_IsFalse() =>
        CastAppPresence.HasApp(null, Now).Should().BeFalse();

    // Only the app joins the device bus (the web receiver never does).
    [Fact]
    public void HasApp_OnTheDeviceBusNow_IsTrue() =>
        CastAppPresence.HasApp(null, Now, onDeviceBus: true).Should().BeTrue();

    [Fact]
    public async Task Registry_RemembersTheAppJoiningTheBus_AcrossARestart()
    {
        FakeConfigurationStore store = new();
        Ulid tv = Ulid.NewUlid();
        DeviceBusRegistry before = Registry(store);
        before.AppSeenAt(tv).Should().BeNull();

        await before.Register(tv, new System.Net.WebSockets.ClientWebSocket());

        Registry(store).AppSeenAt(tv).Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));
    }

    private static DeviceBusRegistry Registry(FakeConfigurationStore store) =>
        new(
            new DeviceQueries(new InMemoryMedia()),
            Mock.Of<IHubContext<DeviceHub>>(),
            Mock.Of<ICastMdnsRegistry>(),
            configurationStore: store
        );
}
