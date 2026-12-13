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

using NoMercy.Networking.Devices;
using NoMercy.Networking.Http;
using NoMercy.Networking.Messaging;
using Xunit;

namespace NoMercy.Tests.Networking;

[Trait("Category", "Unit")]
public sealed class DeviceIdentityTests
{
    [Fact]
    public void Same_IgnoresCase()
    {
        DeviceIdentity.Same("Abc-123", "aBC-123").Should().BeTrue();
    }

    [Fact]
    public void Same_NullOrEmptyIsNeverTheSameDevice()
    {
        DeviceIdentity.Same(null, null).Should().BeFalse();
        DeviceIdentity.Same("", "").Should().BeFalse();
        DeviceIdentity.Same("abc", null).Should().BeFalse();
    }

    [Fact]
    public void RegisterDeviceConnection_SameDeviceInOtherCase_IsNotASecondArrival()
    {
        ConnectedClients clients = new();
        clients.RegisterDeviceConnection("ABC-123").Should().BeTrue();

        clients.RegisterDeviceConnection("abc-123").Should().BeFalse();
    }

    [Fact]
    public void ReleaseDeviceConnection_OtherCaseReleasesTheSameDevice()
    {
        ConnectedClients clients = new();
        clients.RegisterDeviceConnection("ABC-123");

        clients.ReleaseDeviceConnection("abc-123").Should().BeTrue();
    }

    [Fact]
    public void IsDeviceOnHub_MatchesDeviceAndHubIgnoringCase()
    {
        ConnectedClients clients = new();
        clients.Clients["c1"] = new Client { DeviceId = "ABC-123", Endpoint = "/musicHub" };

        clients.IsDeviceOnHub("abc-123", "musicHub").Should().BeTrue();
        clients.IsDeviceOnHub("abc-123", "videoHub").Should().BeFalse();
        clients.IsDeviceOnHub("other", "musicHub").Should().BeFalse();
    }
}
