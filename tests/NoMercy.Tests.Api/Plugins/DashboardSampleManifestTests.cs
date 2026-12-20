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

using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using NoMercy.Plugin.Samples.Dashboard;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Capabilities;
using Xunit;

namespace NoMercy.Tests.Api.Plugins;

public class DashboardSampleManifestTests
{
    private static PluginCapabilities? ShippedCapabilities()
    {
        string manifestPath = Path.Combine(
            Path.GetDirectoryName(typeof(DashboardSamplePlugin).Assembly.Location)!,
            "plugin.json"
        );
        JsonNode? capabilities = JsonNode.Parse(File.ReadAllText(manifestPath))?["capabilities"];

        return capabilities?.Deserialize<PluginCapabilities>();
    }

    [Fact]
    public void Manifest_ForAPluginThatServesScreens_DeclaresTheUiHook()
    {
        typeof(IUiPlugin).IsAssignableFrom(typeof(DashboardSamplePlugin)).Should().BeTrue();

        PluginCapabilityGuard
            .DeclaresHook(ShippedCapabilities(), PluginHookCapability.Ui)
            .Should()
            .BeTrue(
                "the plugin view endpoint answers 404 for a plugin whose manifest does not declare ui"
            );
    }
}
