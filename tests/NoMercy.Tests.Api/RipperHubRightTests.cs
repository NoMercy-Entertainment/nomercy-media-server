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
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NoMercy.Api.Hubs;
using NoMercy.Authorization;
using NoMercy.Data.Activity;
using NoMercy.Database;
using NoMercy.Networking.Messaging;
using NoMercy.OpticalMedia.Drives;
using Xunit;

namespace NoMercy.Tests.Api;

[Trait("Category", "Authorization")]
public class RipperHubRightTests
{
    [Fact]
    public async Task GetDriveState_IsForbidden_WhenOnlyOpticalManageIsMissing()
    {
        Mock<IMediaAuthorizationPolicy> policy = new();
        policy.Setup(p => p.Holds(It.IsAny<ClaimsPrincipal>(), It.IsAny<string>())).Returns(true);
        policy
            .Setup(p => p.Holds(It.IsAny<ClaimsPrincipal>(), MediaPermissionKeys.OpticalManage))
            .Returns(false);
        Mock<IDriveMonitor> driveMonitor = new();

        DefaultHttpContext httpContext = new()
        {
            RequestServices = new ServiceCollection()
                .AddSingleton(policy.Object)
                .BuildServiceProvider(),
        };
        RipperHub hub = new(
            NullLogger<RipperHub>.Instance,
            new HttpContextAccessor { HttpContext = httpContext },
            Mock.Of<IDbContextFactory<MediaContext>>(),
            new ConnectedClients(),
            Mock.Of<IActivityLogger>(),
            driveMonitor.Object,
            null!
        );
        Mock<HubCallerContext> context = new();
        context.Setup(c => c.User).Returns(new ClaimsPrincipal(new ClaimsIdentity("TestAuth")));
        hub.Context = context.Object;

        object? result = await hub.GetDriveState("/dev/sr0");

        result.Should().BeOfType<HubCommandResult>().Which.ErrorCode.Should().Be("forbidden");
        driveMonitor.Verify(monitor => monitor.GetDrives(), Times.Never);
    }
}
