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

using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using NoMercy.Api.Controllers.V1.Dashboard.Plugins;
using NoMercy.Api.DashboardWrites;
using NoMercy.Authorization;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.UserData;
using Xunit;

namespace NoMercy.Tests.Api.Plugins;

[Trait("Category", "Unit")]
public class PluginUserDataAccessTests
{
    private static readonly Ulid PluginId = Ulid.NewUlid();

    private static PluginUserDataController Build(Guid caller, bool holdsPluginsManage)
    {
        Mock<IMediaAuthorizationPolicy> policy = new();
        policy
            .Setup(check =>
                check.Holds(It.IsAny<ClaimsPrincipal?>(), MediaPermissionKeys.PluginsManage)
            )
            .Returns(holdsPluginsManage);

        PluginUserDataExporter exporter = new(Path.GetTempPath());
        PluginUserDataController controller = new(
            new PluginUserDataWrites(Mock.Of<IPluginManager>(), policy.Object, exporter),
            exporter
        )
        {
            ControllerContext = new()
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new(
                        new ClaimsIdentity(
                            [new(ClaimTypes.NameIdentifier, caller.ToString())],
                            "test"
                        )
                    ),
                },
            },
        };

        return controller;
    }

    [Fact]
    public void Destroy_ForAnotherUserWithoutPluginsManage_IsRefused()
    {
        PluginUserDataController controller = Build(Guid.NewGuid(), holdsPluginsManage: false);

        ((ObjectResult)controller.Destroy(PluginId, Guid.NewGuid()))
            .StatusCode.Should()
            .Be(StatusCodes.Status403Forbidden);
    }

    [Fact]
    public void Destroy_ForAnotherUserWithPluginsManage_PassesTheAccessCheck()
    {
        PluginUserDataController controller = Build(Guid.NewGuid(), holdsPluginsManage: true);

        ((ObjectResult)controller.Destroy(PluginId, Guid.NewGuid()))
            .StatusCode.Should()
            .Be(StatusCodes.Status404NotFound);
    }

    [Fact]
    public void Destroy_ForTheCallerWithoutPluginsManage_PassesTheAccessCheck()
    {
        Guid caller = Guid.NewGuid();
        PluginUserDataController controller = Build(caller, holdsPluginsManage: false);

        ((ObjectResult)controller.Destroy(PluginId, caller))
            .StatusCode.Should()
            .Be(StatusCodes.Status404NotFound);
    }
}
