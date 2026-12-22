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
using NoMercy.Authorization;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Guests;
using Xunit;

namespace NoMercy.Tests.Realtime.Callers;

[Trait("Category", "Unit")]
public sealed class RealtimeCallersGuestTests
{
    private static readonly Guid Account = Guid.Parse("00000000-0000-4000-8000-000000000031");

    private readonly Mock<IMediaAuthorizationPolicy> _policy = new();
    private readonly Mock<IGuestGrants> _grants = new();

    private RealtimeCaller? Open()
    {
        Mock<IHttpContextFeature> feature = new();
        feature.SetupGet(f => f.HttpContext).Returns(new DefaultHttpContext());
        FeatureCollection features = new();
        features.Set(feature.Object);
        Mock<HubCallerContext> context = new();
        context
            .SetupGet(c => c.User)
            .Returns(
                new ClaimsPrincipal(
                    new ClaimsIdentity([new(ClaimTypes.NameIdentifier, Account.ToString())], "Test")
                )
            );
        context.SetupGet(c => c.Features).Returns(features);

        return new RealtimeCallers(_policy.Object, _grants.Object).Of(context.Object);
    }

    private static RealtimeCaller GroupGuest() =>
        RealtimeCaller.Guest(
            "grant-1",
            "group-7",
            new HashSet<string> { GuestPermission.PlaybackRead }
        );

    [Fact]
    public void Of_AnAllowedMember_IsNeverAskedForAGuestGrantAndStaysAMember()
    {
        _policy
            .Setup(p => p.Holds(It.IsAny<ClaimsPrincipal?>(), MediaPermissionKeys.ServerInfo))
            .Returns(true);
        _grants.Setup(g => g.GuestOf(It.IsAny<ClaimsPrincipal>())).Returns(GroupGuest());

        RealtimeCaller? caller = Open();

        caller!.IsGuest.Should().BeFalse();
        caller.UserId.Should().Be(Account);
        _grants.Verify(g => g.GuestOf(It.IsAny<ClaimsPrincipal>()), Times.Never);
    }

    [Fact]
    public void Of_ANonMemberWithAGuestGrant_IsThatGuestWithItsPermissions()
    {
        _grants.Setup(g => g.GuestOf(It.IsAny<ClaimsPrincipal>())).Returns(GroupGuest());

        RealtimeCaller? caller = Open();

        caller!.IsGuest.Should().BeTrue();
        caller.Permissions.Should().BeEquivalentTo([GuestPermission.PlaybackRead]);
    }

    [Fact]
    public void Of_ANonMemberWithoutAGuestGrant_IsNobody()
    {
        Open().Should().BeNull();
    }
}
