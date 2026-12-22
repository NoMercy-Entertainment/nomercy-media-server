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
using Microsoft.Extensions.DependencyInjection;
using Moq;
using NoMercy.Authorization;

namespace NoMercy.Tests.Api.Authorization;

/// <summary>The context of a request whose caller holds one right and no other.</summary>
public static class AuthorizedRequest
{
    public static ControllerContext Holding(Guid userId, string permissionKey)
    {
        Mock<IMediaAuthorizationPolicy> policy = new();
        policy
            .Setup(value => value.Holds(It.IsAny<ClaimsPrincipal?>(), permissionKey))
            .Returns(true);
        ServiceCollection services = new();
        services.AddSingleton(policy.Object);

        return new()
        {
            HttpContext = new DefaultHttpContext
            {
                RequestServices = services.BuildServiceProvider(),
                User = AuthorizationTestPrincipals.PrincipalFor(userId),
            },
        };
    }
}
