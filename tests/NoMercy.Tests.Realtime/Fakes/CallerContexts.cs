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
using Microsoft.AspNetCore.Http.Connections.Features;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;
using Moq;

namespace NoMercy.Tests.Realtime.Fakes;

/// <summary>A hub connection context for a signed-in account, with the HTTP request it opened.</summary>
internal static class CallerContexts
{
    public static ClaimsPrincipal PrincipalOf(Guid userId) =>
        new(new ClaimsIdentity([new(ClaimTypes.NameIdentifier, userId.ToString())], "Test"));

    public static HubCallerContext Of(Guid userId, Action<HttpContext>? request = null)
    {
        DefaultHttpContext http = new();
        request?.Invoke(http);
        Mock<IHttpContextFeature> feature = new();
        feature.SetupGet(f => f.HttpContext).Returns(http);
        FeatureCollection features = new();
        features.Set(feature.Object);
        Mock<HubCallerContext> context = new();
        context.SetupGet(c => c.User).Returns(PrincipalOf(userId));
        context.SetupGet(c => c.Features).Returns(features);

        return context.Object;
    }
}
