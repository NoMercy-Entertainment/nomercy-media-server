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

using System.Net.WebSockets;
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
using NoMercy.Database.Queries.Devices;
using NoMercy.Networking.Messaging;
using NoMercy.Tests.Database.Queries;
using Xunit;

namespace NoMercy.Tests.Api.WebSockets;

[Trait("Category", "Authorization")]
public class DeviceBusEndpointRightTests
{
    [Fact]
    public async Task Connect_CachedMemberWithoutAnyNamedRight_AcceptsTheSocket()
    {
        Guid userId = Guid.NewGuid();
        Mock<IHttpWebSocketFeature> webSockets = NewWebSocketFeature();
        DefaultHttpContext httpContext = NewHttpContext(userId, webSockets);

        await NewEndpoint(userId, true, httpContext).Connect();

        httpContext.Response.StatusCode.Should().NotBe(StatusCodes.Status401Unauthorized);
        webSockets.Verify(
            feature => feature.AcceptAsync(It.IsAny<WebSocketAcceptContext>()),
            Times.Once
        );
    }

    [Fact]
    public async Task Connect_AccountMissingFromTheUserCache_IsRefusedAndNeverAcceptsTheSocket()
    {
        Guid userId = Guid.NewGuid();
        Mock<IHttpWebSocketFeature> webSockets = NewWebSocketFeature();
        DefaultHttpContext httpContext = NewHttpContext(userId, webSockets);

        await NewEndpoint(userId, false, httpContext).Connect();

        httpContext.Response.StatusCode.Should().Be(StatusCodes.Status401Unauthorized);
        webSockets.Verify(
            feature => feature.AcceptAsync(It.IsAny<WebSocketAcceptContext>()),
            Times.Never
        );
    }

    private static Mock<IHttpWebSocketFeature> NewWebSocketFeature()
    {
        Mock<WebSocket> closedSocket = new();
        closedSocket.SetupGet(socket => socket.State).Returns(WebSocketState.Closed);
        Mock<IHttpWebSocketFeature> webSockets = new();
        webSockets.SetupGet(feature => feature.IsWebSocketRequest).Returns(true);
        webSockets
            .Setup(feature => feature.AcceptAsync(It.IsAny<WebSocketAcceptContext>()))
            .ReturnsAsync(closedSocket.Object);
        return webSockets;
    }

    private static DefaultHttpContext NewHttpContext(
        Guid userId,
        Mock<IHttpWebSocketFeature> webSockets
    )
    {
        DefaultHttpContext httpContext = new()
        {
            User = new ClaimsPrincipal(
                new ClaimsIdentity([new(ClaimTypes.NameIdentifier, userId.ToString())], "TestAuth")
            ),
        };
        httpContext.Features.Set(webSockets.Object);
        return httpContext;
    }

    private static DeviceBusEndpoint NewEndpoint(
        Guid userId,
        bool userIsCached,
        DefaultHttpContext httpContext
    )
    {
        User? cached = userIsCached switch
        {
            true => new User { Id = userId },
            false => null,
        };
        Mock<IUserCache> userCache = new();
        userCache.Setup(cache => cache.GetUser(userId)).Returns(cached);

        return new(
            new DeviceEdits(new InMemoryMedia()),
            userCache.Object,
            null!,
            null!,
            null!,
            new ConnectedClients(),
            NullLogger<DeviceBusEndpoint>.Instance
        )
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext },
        };
    }
}
