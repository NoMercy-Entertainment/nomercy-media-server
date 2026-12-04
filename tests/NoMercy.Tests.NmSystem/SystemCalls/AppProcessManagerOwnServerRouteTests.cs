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

using NoMercy.NmSystem.SystemCalls;

namespace NoMercy.Tests.NmSystem.SystemCalls;

public class AppProcessManagerOwnServerRouteTests
{
    [Fact]
    public void OwnServerRoute_KnownId_SelectsThatServer()
    {
        string id = Guid.NewGuid().ToString();

        string? route = AppProcessManager.OwnServerRoute(id);

        route.Should().Be($"/setup/select-servers?server={id}");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public void OwnServerRoute_NoIdKnownYet_GivesNoRoute(string? id)
    {
        AppProcessManager.OwnServerRoute(id).Should().BeNull();
    }

    [Fact]
    public void OwnServerRoute_IdWithReservedCharacters_IsEscaped()
    {
        AppProcessManager
            .OwnServerRoute("a&b=c")
            .Should()
            .Be("/setup/select-servers?server=a%26b%3Dc");
    }
}
