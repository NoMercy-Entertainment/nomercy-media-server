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
using Microsoft.Extensions.Primitives;
using Moq;
using NoMercy.Authorization;
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Guests;
using Xunit;

namespace NoMercy.Tests.Realtime.Callers;

[Trait("Category", "Unit")]
public sealed class RealtimeCallersTests
{
    private static readonly Guid Me = Guid.Parse("00000000-0000-4000-8000-000000000001");

    private static RealtimeCaller Open(Action<HttpContext> request)
    {
        Mock<IMediaAuthorizationPolicy> policy = new();
        policy.Setup(p => p.IsAllowed(It.IsAny<ClaimsPrincipal?>())).Returns(true);
        DefaultHttpContext http = new();
        request(http);
        Mock<IHttpContextFeature> feature = new();
        feature.SetupGet(f => f.HttpContext).Returns(http);
        FeatureCollection features = new();
        features.Set(feature.Object);
        Mock<HubCallerContext> context = new();
        context
            .SetupGet(c => c.User)
            .Returns(
                new ClaimsPrincipal(
                    new ClaimsIdentity([new(ClaimTypes.NameIdentifier, Me.ToString())], "Test")
                )
            );
        context.SetupGet(c => c.Features).Returns(features);

        return new RealtimeCallers(policy.Object, Mock.Of<IGuestGrants>()).Of(context.Object)!;
    }

    [Fact]
    public void Of_WithACountryHeader_CarriesTheCountry()
    {
        RealtimeCaller caller = Open(http => http.Request.Headers["country"] = "NL");

        caller.Country.Should().Be("NL");
    }

    [Fact]
    public void Of_WithoutACountryHeader_CarriesTheDefaultCountry()
    {
        RealtimeCaller caller = Open(_ => { });

        caller.Country.Should().Be("US");
    }

    [Fact]
    public void Of_WithAnAcceptLanguage_CarriesTheLanguageCode()
    {
        RealtimeCaller caller = Open(http => http.Request.Headers.AcceptLanguage = "nl_NL");

        caller.Language.Should().Be("nl");
    }

    [Fact]
    public void Of_WithAnAccessTokenInTheQuery_CarriesItAsTheBearer()
    {
        RealtimeCaller caller = Open(http =>
            http.Request.QueryString = new("?access_token=token-1")
        );

        caller.Bearer.Should().Be("token-1");
    }

    [Fact]
    public void Of_WithABearerHeader_CarriesTheTokenWithoutTheScheme()
    {
        RealtimeCaller caller = Open(http =>
            http.Request.Headers.Authorization = new StringValues("Bearer token-2")
        );

        caller.Bearer.Should().Be("token-2");
    }
}
