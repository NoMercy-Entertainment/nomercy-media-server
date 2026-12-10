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

using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using NoMercy.Api.Filters;
using NoMercy.Networking.Discovery;
using Xunit;

namespace NoMercy.Tests.Api.Filters;

[Trait("Category", "Unit")]
public class LocalManagementOnlyAttributeTests
{
    [Fact]
    public void OnAuthorization_ManagementTransport_AllowsRequest()
    {
        AuthorizationFilterContext context = CreateContext(null);
        context.HttpContext.Features.Set(LocalManagementTransportFeature.Instance);

        new LocalManagementOnlyAttribute().OnAuthorization(context);

        context.Result.Should().BeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    [InlineData("192.0.2.10")]
    [InlineData("2001:db8::1")]
    public void OnAuthorization_WithoutManagementTransport_IsRefused(string? remoteAddress)
    {
        AuthorizationFilterContext context = CreateContext(
            remoteAddress switch
            {
                null => null,
                _ => IPAddress.Parse(remoteAddress),
            }
        );

        new LocalManagementOnlyAttribute().OnAuthorization(context);

        context.Result.Should().BeOfType<JsonResult>().Which.StatusCode.Should().Be(403);
    }

    private static AuthorizationFilterContext CreateContext(IPAddress? remoteAddress)
    {
        DefaultHttpContext httpContext = new() { Connection = { RemoteIpAddress = remoteAddress } };

        return new(new(httpContext, new(), new()), []);
    }
}
