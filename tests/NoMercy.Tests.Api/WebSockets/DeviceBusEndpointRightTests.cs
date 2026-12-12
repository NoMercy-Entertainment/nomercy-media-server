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
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NoMercy.Api.WebSockets;
using NoMercy.Authorization;
using NoMercy.Data.Repositories;
using NoMercy.Database.Models.Users;
using NoMercy.Networking.Messaging;
using Xunit;

namespace NoMercy.Tests.Api.WebSockets;

[Trait("Category", "Authorization")]
public class DeviceBusEndpointRightTests
{
    [Fact]
    public async Task Connect_AccountWithoutServerInfo_IsRefusedWithUnauthorizedAndNeverAcceptsTheSocket()
    {
        Guid userId = Guid.NewGuid();
        Mock<IUserCache> userCache = new();
        userCache.Setup(cache => cache.GetUser(userId)).Returns(new User { Id = userId });
        Mock<IMediaAuthorizationPolicy> policy = new();
        policy
            .Setup(p => p.Holds(It.IsAny<ClaimsPrincipal>(), MediaPermissionKeys.ServerInfo))
            .Returns(false);
        Mock<IHttpWebSocketFeature> webSockets = new();
        webSockets.SetupGet(feature => feature.IsWebSocketRequest).Returns(true);

        DefaultHttpContext httpContext = new()
        {
            User = new ClaimsPrincipal(
                new ClaimsIdentity([new(ClaimTypes.NameIdentifier, userId.ToString())], "TestAuth")
            ),
        };
        httpContext.Features.Set(webSockets.Object);

        DeviceBusEndpoint endpoint = new(
            Mock.Of<IDeviceStateRepository>(),
            userCache.Object,
            policy.Object,
            null!,
            null!,
            null!,
            new ConnectedClients(),
            NullLogger<DeviceBusEndpoint>.Instance
        )
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext },
        };

        await endpoint.Connect();

        httpContext.Response.StatusCode.Should().Be(StatusCodes.Status401Unauthorized);
        webSockets.Verify(
            feature => feature.AcceptAsync(It.IsAny<WebSocketAcceptContext>()),
            Times.Never
        );
    }
}
