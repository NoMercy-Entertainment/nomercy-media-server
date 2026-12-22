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
using Microsoft.AspNetCore.Mvc;
using Moq;
using NoMercy.Api.Controllers.V1.Dashboard.Plugins;
using NoMercy.Api.DashboardWrites;
using NoMercy.PluginSdk;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Capabilities;
using NoMercy.PluginSdk.Sideload;
using NoMercy.Storage;
using Xunit;

namespace NoMercy.Tests.Api.Dashboard;

/// <summary>Every write and revoke path of the dashboard keeps a guest to the four named rights and closes guests when a grant goes.</summary>
public class PluginGuestGrantEndpointTests
{
    private static readonly Ulid PluginId = Ulid.NewUlid();

    private readonly Mock<IPluginManager> _pluginManager = new();
    private readonly Mock<IPluginGrantStore> _grantStore = new();
    private readonly Mock<IPluginGuestRevoker> _guestRevoker = new();

    private PluginController BuildController(PluginCapabilities? capabilities = null)
    {
        _pluginManager
            .Setup(manager => manager.GetInstalledPlugins())
            .Returns([
                new()
                {
                    Id = PluginId,
                    Name = "Guest Plugin",
                    Description = "",
                    Version = new(1, 0, 0),
                    Status = PluginStatus.Active,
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
            Mock.Of<IPluginDeveloperModeSource>(),
            guestRevoker: _guestRevoker.Object
        )
        {
            ControllerContext = new() { HttpContext = new DefaultHttpContext() },
        };
    }

    private static PluginCapabilities Declaring(string kind, string value) =>
        new()
        {
            Grants =
            [
                new()
                {
                    Kind = kind,
                    Value = value,
                    Reason = "Lets a friend watch along.",
                },
            ],
        };

    [Theory]
    [InlineData(PluginGrantKind.GuestAccess, "*")]
    [InlineData("Guest.Access", "*")]
    [InlineData("GUEST.ACCESS", "owner")]
    public async Task Consent_ManifestListsAnUngrantableGuestRight_StoresNothingForIt(
        string kind,
        string value
    )
    {
        await BuildController(Declaring(kind, value)).Consent(PluginId, null);

        _grantStore.Verify(
            store => store.Grant(It.IsAny<Ulid>(), It.IsAny<string>(), It.IsAny<string>()),
            Times.Never
        );
    }

    [Fact]
    public async Task Consent_ManifestListsANamedGuestRight_StoresIt()
    {
        await BuildController(Declaring(PluginGrantKind.GuestAccess, GuestPermission.PlaybackRead))
            .Consent(PluginId, null);

        _grantStore.Verify(
            store =>
                store.Grant(PluginId, PluginGrantKind.GuestAccess, GuestPermission.PlaybackRead),
            Times.Once
        );
    }

    [Theory]
    [InlineData(PluginGrantKind.GuestAccess, "*")]
    [InlineData("Guest.Access", "*")]
    [InlineData("GUEST.ACCESS", "owner")]
    public async Task Consent_RequestListsAnUngrantableGuestRight_StoresNothingForIt(
        string kind,
        string value
    )
    {
        await BuildController()
            .Consent(PluginId, new() { Grants = [new() { Kind = kind, Value = value }] });

        _grantStore.Verify(
            store => store.Grant(It.IsAny<Ulid>(), It.IsAny<string>(), It.IsAny<string>()),
            Times.Never
        );
    }

    [Fact]
    public void ResolveGrant_AGuestRightOutsideTheNamedSet_IsRefusedAndNamesTheFourKeys()
    {
        IActionResult result = BuildController()
            .ResolveGrant(
                PluginId,
                new()
                {
                    Kind = "Guest.Access",
                    Value = "*",
                    Granted = true,
                }
            );

        ObjectResult refused = result.Should().BeOfType<ObjectResult>().Subject;
        refused.StatusCode.Should().Be(StatusCodes.Status422UnprocessableEntity);
        refused
            .Value.Should()
            .BeOfType<ProblemDetails>()
            .Which.Detail.Should()
            .Contain(GuestPermission.PlaybackRead)
            .And.Contain(GuestPermission.PlaybackControl)
            .And.Contain(GuestPermission.PlaybackStart)
            .And.Contain(GuestPermission.HistoryWrite);
        _grantStore.Verify(
            store => store.Grant(It.IsAny<Ulid>(), It.IsAny<string>(), It.IsAny<string>()),
            Times.Never
        );
    }

    [Theory]
    [InlineData(PluginGrantKind.GuestAccess)]
    [InlineData("Guest.Access")]
    [InlineData("GUEST.ACCESS")]
    public async Task RevokeGrant_GuestAccessInAnyCasing_ClosesThePluginsGuests(string kind)
    {
        _grantStore
            .Setup(store => store.HeldBy(PluginId))
            .Returns([
                new()
                {
                    PluginId = PluginId,
                    Kind = PluginGrantKind.GuestAccess,
                    Value = GuestPermission.PlaybackControl,
                },
            ]);

        await BuildController().RevokeGrant(PluginId, kind, GuestPermission.PlaybackControl);

        _guestRevoker.Verify(revoker => revoker.RevokeAsync(PluginId), Times.Once);
    }

    [Fact]
    public async Task RevokeGrant_AnotherKind_LeavesTheGuestsOpen()
    {
        _grantStore
            .Setup(store => store.HeldBy(PluginId))
            .Returns([
                new()
                {
                    PluginId = PluginId,
                    Kind = PluginGrantKind.NetworkHost,
                    Value = "tracker.example",
                },
            ]);

        await BuildController()
            .RevokeGrant(PluginId, PluginGrantKind.NetworkHost, "tracker.example");

        _guestRevoker.Verify(revoker => revoker.RevokeAsync(It.IsAny<Ulid>()), Times.Never);
    }

    [Fact]
    public async Task RevokeConsent_ClosesThePluginsGuests()
    {
        await BuildController().RevokeConsent(PluginId);

        _guestRevoker.Verify(revoker => revoker.RevokeAsync(PluginId), Times.Once);
    }
}
