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

using NoMercy.Launcher.Services;
using Xunit;

namespace NoMercy.Tests.Launcher.Services;

public class ServerProcessLauncherOwnServerTests
{
    private static (ServerProcessLauncher Launcher, List<string?> Routes) Create()
    {
        List<string?> routes = [];
        ServerProcessLauncher launcher = new(
            null,
            null,
            launchApp: route =>
            {
                routes.Add(route);
                return Task.FromResult(true);
            }
        );
        return (launcher, routes);
    }

    [Fact]
    public async Task LaunchApp_NoRouteAndOwnIdKnown_OpensTheOwnServer()
    {
        (ServerProcessLauncher launcher, List<string?> routes) = Create();
        string id = Guid.NewGuid().ToString();
        launcher.OwnServerId = id;

        await launcher.LaunchAppAsync();

        routes.Should().Equal($"/setup/select-servers?server={id}");
    }

    [Fact]
    public async Task LaunchApp_ExplicitRoute_StaysAsTheCallerGaveIt()
    {
        (ServerProcessLauncher launcher, List<string?> routes) = Create();
        launcher.OwnServerId = Guid.NewGuid().ToString();

        await launcher.LaunchAppAsync("/music");

        routes.Should().Equal("/music");
    }

    [Fact]
    public async Task LaunchApp_NoIdKnownYet_PassesNoRoute()
    {
        (ServerProcessLauncher launcher, List<string?> routes) = Create();

        await launcher.LaunchAppAsync();

        routes.Should().Equal(new string?[] { null });
    }
}
