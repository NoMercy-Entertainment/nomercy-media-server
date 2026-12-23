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

using FluentAssertions;
using NoMercy.PluginSdk.OutOfProcess;
using Xunit;

namespace NoMercy.Tests.Plugins;

/// <summary>
/// A plugin running somewhere else, as everything above the loader sees it.
/// <para>
/// The registry, the dashboard and every screen hold an IPlugin. If a remote
/// one cannot be one of those, the isolation setting can never be honored
/// without changing every caller, which is why the load path stopped here.
/// </para>
/// </summary>
[Trait("Category", "Unit")]
public class RemotePluginTests
{
    private static readonly Ulid PluginId = Ulid.NewUlid();

    private static PluginDescription Described() =>
        new(PluginId, "Internet Radio", "Stations, over the internet", new Version(2, 1));

    /// <summary>
    /// The dashboard lists plugins whose process is stopped or crashed. Asking
    /// the process for its own name would leave exactly those nameless, on the
    /// screen that offers to start them.
    /// </summary>
    [Fact]
    public void TheNameAndVersionAreAnsweredWithNoProcessRunning()
    {
        RemotePlugin plugin = new(Described(), () => Task.CompletedTask);

        plugin.Name.Should().Be("Internet Radio");
        plugin.Id.Should().Be(PluginId);
        plugin.Version.Should().Be(new Version(2, 1));
    }

    [Fact]
    public void DisposeStopsTheProcess()
    {
        int stopped = 0;

        RemotePlugin plugin = new(
            Described(),
            () =>
            {
                stopped++;
                return Task.CompletedTask;
            }
        );

        plugin.Dispose();

        stopped.Should().Be(1);
    }
}
