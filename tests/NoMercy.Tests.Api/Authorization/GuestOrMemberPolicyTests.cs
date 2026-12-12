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
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NoMercy.Realtime;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;

namespace NoMercy.Tests.Api.Authorization;

[Trait("Category", "Authorization")]
public sealed class GuestOrMemberPolicyTests(NoMercyApiFactory factory)
    : IClassFixture<NoMercyApiFactory>
{
    private static readonly Guid NotAMember = Guid.Parse("00000000-0000-4000-8000-000000000021");

    private IAuthorizationService Service() =>
        factory.Services.GetRequiredService<IAuthorizationService>();

    private static ClaimsPrincipal Principal(params string[] scopes)
    {
        List<Claim> claims = [new(ClaimTypes.NameIdentifier, NotAMember.ToString())];
        claims.AddRange(scopes.Select(scope => new Claim("scope", scope)));
        return new(new ClaimsIdentity(claims, "TestScheme"));
    }

    [Fact]
    public async Task GuestOrMember_NonMemberTokenWithTheApiScope_Passes()
    {
        AuthorizationResult result = await Service()
            .AuthorizeAsync(Principal("openid profile"), RealtimePolicies.GuestOrMember);

        result.Succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task Api_NonMemberTokenWithTheApiScope_StillFails()
    {
        AuthorizationResult result = await Service()
            .AuthorizeAsync(Principal("openid profile"), "api");

        result.Succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task GuestOrMember_TokenWithoutTheApiScope_Fails()
    {
        AuthorizationResult result = await Service()
            .AuthorizeAsync(Principal("email"), RealtimePolicies.GuestOrMember);

        result.Succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task GuestOrMember_UnauthenticatedUser_Fails()
    {
        AuthorizationResult result = await Service()
            .AuthorizeAsync(
                new ClaimsPrincipal(new ClaimsIdentity()),
                RealtimePolicies.GuestOrMember
            );

        result.Succeeded.Should().BeFalse();
    }
}
