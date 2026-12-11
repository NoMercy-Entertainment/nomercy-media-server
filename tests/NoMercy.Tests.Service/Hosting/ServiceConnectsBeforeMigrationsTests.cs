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

using NoMercy.Tests.Common;

namespace NoMercy.Tests.Service.Hosting;

/// <summary>
/// The service manager gives a service 30 seconds to connect. A fresh install runs
/// 75 migrations first, so the connection has to be the first step of the bootstrapper.
/// </summary>
[Trait("Category", "Unit")]
public sealed class ServiceConnectsBeforeMigrationsTests
{
    [Fact]
    public void Bootstrapper_Connects_To_The_Service_Manager_Before_Any_Boot_Work()
    {
        string source = File.ReadAllText(
            RepoPaths.At("src/NoMercy.Service/Hosting/ServerBootstrapper.cs")
        );

        int connect = source.IndexOf(
            "ServiceLifetimeOwner.Shared.ConnectAsync",
            StringComparison.Ordinal
        );
        int firstBootWork = source.IndexOf(
            "ServerRestartPlan.WaitForPreviousServer",
            StringComparison.Ordinal
        );
        int migrations = source.IndexOf("new PreMigrationBackup(", StringComparison.Ordinal);

        connect.Should().BeGreaterThanOrEqualTo(0, "the bootstrapper connects the service first");
        connect.Should().BeLessThan(firstBootWork);
        connect.Should().BeLessThan(migrations);
    }
}
