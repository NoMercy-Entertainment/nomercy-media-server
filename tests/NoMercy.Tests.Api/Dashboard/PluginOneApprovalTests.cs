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

using Microsoft.AspNetCore.Http;
using Moq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.Api.Controllers.V1.Dashboard.Plugins;
using NoMercy.Api.DashboardWrites;
using NoMercy.Api.DTOs.Dashboard;
using NoMercy.PluginSdk;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Capabilities;
using NoMercy.PluginSdk.Sideload;
using NoMercy.Storage;
using Xunit;

namespace NoMercy.Tests.Api.Dashboard;

/// <summary>
/// The owner approves a plugin once. What the manifest lists for them to grant
/// is recorded by the same consent call, on the server, so a client that
/// sends no grants gives the same result as one that does.
/// </summary>
public class PluginOneApprovalTests
{
    private static readonly Ulid PluginId = Ulid.NewUlid();

    private readonly Mock<IPluginGrantStore> _grantStore = new();
    private readonly Mock<IPluginManager> _pluginManager = new();

    private PluginController BuildController(PluginCapabilities capabilities)
    {
        _pluginManager
            .Setup(manager => manager.GetInstalledPlugins())
            .Returns([
                new()
                {
                    Id = PluginId,
                    Name = "Example",
                    Description = "",
                    Version = new(2, 0, 9),
                    Status = PluginStatus.Disabled,
                    Capabilities = capabilities,
                },
            ]);

        IPluginConsentService consent = Mock.Of<IPluginConsentService>();

        return new(
            _pluginManager.Object,
            consent,
            _grantStore.Object,
            new PluginWrites(_pluginManager.Object, consent, _grantStore.Object),
            Mock.Of<IPluginRestartAdvisor>(),
            Mock.Of<IStorageDriver>(),
            Mock.Of<IPluginDeveloperModeSource>()
        )
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext() },
        };
    }

    private static PluginCapabilities Listing() =>
        new()
        {
            Rest = true,
            Grants =
            [
                new()
                {
                    Kind = "capability.media.proxy",
                    Value = PluginGrant.Everything,
                    Reason = "Plays radio streams.",
                },
                new()
                {
                    Kind = "player.source",
                    Value = "radio.example",
                    Reason = "Plays radio.",
                },
            ],
        };

    [Fact]
    public async Task Consent_WithNoBody_RecordsEveryGrantTheManifestLists()
    {
        PluginController controller = BuildController(Listing());

        await controller.Consent(PluginId, null);

        _grantStore.Verify(
            store => store.Grant(PluginId, "capability.media.proxy", PluginGrant.Everything),
            Times.Once
        );
        _grantStore.Verify(
            store => store.Grant(PluginId, "player.source", "radio.example"),
            Times.Once
        );
    }

    [Fact]
    public async Task Consent_WithTheSameGrantsInTheBody_RecordsThemOncePerCall()
    {
        PluginController controller = BuildController(Listing());

        await controller.Consent(
            PluginId,
            new() { Grants = [new() { Kind = "player.source", Value = "radio.example" }] }
        );

        _grantStore.Verify(
            store => store.Grant(PluginId, "capability.media.proxy", PluginGrant.Everything),
            Times.Once
        );
        _grantStore.Verify(
            store => store.Grant(PluginId, "player.source", "radio.example"),
            Times.AtLeastOnce
        );
    }

    [Fact]
    public async Task Consent_ForAManifestThatListsNothing_RecordsNoGrant()
    {
        PluginController controller = BuildController(new() { Rest = true });

        await controller.Consent(PluginId, null);

        _grantStore.Verify(
            store => store.Grant(It.IsAny<Ulid>(), It.IsAny<string>(), It.IsAny<string>()),
            Times.Never
        );
    }

    [Fact]
    public void Show_NeverRecordsAGrant()
    {
        PluginController controller = BuildController(Listing());

        controller.Show(PluginId);
        controller.Index();

        _grantStore.Verify(
            store => store.Grant(It.IsAny<Ulid>(), It.IsAny<string>(), It.IsAny<string>()),
            Times.Never
        );
    }

    [Fact]
    public void ThePluginResponse_CarriesTheListedGrantsAsAnAddedField()
    {
        PluginInfo info = new()
        {
            Id = PluginId,
            Name = "Example",
            Description = "",
            Version = new(2, 0, 9),
            Status = PluginStatus.Disabled,
            Capabilities = Listing(),
        };

        JObject json = JObject.Parse(JsonConvert.SerializeObject(new PluginInfoDto(info)));

        JArray listed = (JArray)json["requested_grants"]!;
        listed.Should().HaveCount(2);
        listed[0]!["kind"]!.Value<string>().Should().Be("capability.media.proxy");
        listed[0]!["value"]!.Value<string>().Should().Be("*");
        listed[0]!["reason"]!.Value<string>().Should().Be("Plays radio streams.");
        json["grants"].Should().NotBeNull();
        json["capabilities"].Should().NotBeNull();
    }
}
