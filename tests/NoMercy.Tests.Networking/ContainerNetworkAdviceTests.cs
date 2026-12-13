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
using NoMercy.Networking.Discovery;
using Xunit;

namespace NoMercy.Tests.Networking;

[Trait("Category", "Unit")]
public class ContainerNetworkAdviceTests
{
    [Theory]
    [InlineData(true, "172.17.0.2", true)]
    [InlineData(true, "172.20.5.9", true)]
    [InlineData(false, "172.17.0.2", false)]
    [InlineData(true, "192.0.2.10", false)]
    [InlineData(true, "172.31.255.254", true)]
    [InlineData(true, "10.0.0.5", false)]
    public void IsLikelyDockerBridge_SingleAddress_FollowsContainerFlagAndBridgeRange(
        bool inContainer,
        string address,
        bool expected
    )
    {
        bool result = ContainerNetworkAdvice.IsLikelyDockerBridge(
            inContainer,
            [IPAddress.Parse(address)]
        );

        result.Should().Be(expected);
    }

    [Fact]
    public void IsLikelyDockerBridge_OneLanAddressAmongBridgeAddresses_IsNotABridge()
    {
        bool result = ContainerNetworkAdvice.IsLikelyDockerBridge(
            true,
            [IPAddress.Parse("172.17.0.2"), IPAddress.Parse("192.0.2.10")]
        );

        result.Should().BeFalse();
    }

    [Fact]
    public void IsLikelyDockerBridge_NoAddresses_IsNotABridge()
    {
        ContainerNetworkAdvice.IsLikelyDockerBridge(true, []).Should().BeFalse();
    }
}
