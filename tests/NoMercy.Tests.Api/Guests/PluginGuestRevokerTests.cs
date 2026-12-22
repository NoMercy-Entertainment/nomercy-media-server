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

using Microsoft.AspNetCore.SignalR;
using Moq;
using NoMercy.Authorization;
using NoMercy.Realtime;
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Guests;
using NoMercy.Service.Realtime;
using Xunit;

namespace NoMercy.Tests.Api.Guests;

[Trait("Category", "Authorization")]
public sealed class PluginGuestRevokerTests
{
    private static readonly Ulid GuestPlugin = Ulid.NewUlid();
    private static readonly Ulid OtherPlugin = Ulid.NewUlid();

    private readonly RealtimeConnections _connections = new();
    private readonly PluginGuestRevoker _revoker;

    public PluginGuestRevokerTests()
    {
        Mock<IHubContext<RealtimeHub>> hub = new();
        hub.SetupGet(context => context.Groups).Returns(Mock.Of<IGroupManager>());
        _revoker = new(
            new GuestRevocation(_connections, hub.Object, Mock.Of<IRealtimePublisher>())
        );
    }

    private Mock<HubCallerContext> Open(string connectionId, RealtimeCaller caller)
    {
        Mock<HubCallerContext> context = new();
        context.SetupGet(c => c.ConnectionId).Returns(connectionId);
        _connections.Open(context.Object, caller);

        return context;
    }

    private static RealtimeCaller GuestOf(Ulid plugin, string ticketGrantId) =>
        RealtimeCaller.Guest(PluginGuestGrantId.Of(plugin, ticketGrantId), "group-7");

    [Fact]
    public async Task RevokeAsync_ClosesOnlyTheGuestsOfThatPlugin()
    {
        Mock<HubCallerContext> mine = Open("c-1", GuestOf(GuestPlugin, "friend-1"));
        Mock<HubCallerContext> alsoMine = Open("c-2", GuestOf(GuestPlugin, "friend-2"));
        Mock<HubCallerContext> theirs = Open("c-3", GuestOf(OtherPlugin, "friend-1"));
        Mock<HubCallerContext> member = Open(
            "c-4",
            RealtimeCaller.Member(Guid.NewGuid(), "device-1", MediaRole.Viewer.Keys)
        );

        await _revoker.RevokeAsync(GuestPlugin);

        mine.Verify(context => context.Abort(), Times.Once);
        alsoMine.Verify(context => context.Abort(), Times.Once);
        theirs.Verify(context => context.Abort(), Times.Never);
        member.Verify(context => context.Abort(), Times.Never);
    }

    [Fact]
    public async Task RevokeAsync_DoesNotMarkTheGrantRevokedForeverSoAReconsentedPluginWorks()
    {
        RealtimeCaller guest = GuestOf(GuestPlugin, "friend-1");
        Open("c-1", guest);

        await _revoker.RevokeAsync(GuestPlugin);

        _connections.IsRevoked(guest).Should().BeFalse();
    }

    [Fact]
    public void OwnedBy_APluginIdThatOnlySharesThePrefixText_DoesNotMatch()
    {
        Func<string, bool> owned = PluginGuestGrantId.OwnedBy(GuestPlugin);

        owned(PluginGuestGrantId.Of(GuestPlugin, "friend-1")).Should().BeTrue();
        owned(PluginGuestGrantId.Of(OtherPlugin, "friend-1")).Should().BeFalse();
        owned($"{GuestPlugin}x:friend-1").Should().BeFalse();
    }
}
