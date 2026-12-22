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

using Moq;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Access;
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Rooms;
using NoMercy.Service.Realtime;
using Xunit;

namespace NoMercy.Tests.Service.Realtime;

/// <summary>The events room of an installed plugin opens for every signed-in user who may see the plugin.</summary>
[Trait("Category", "Unit")]
public sealed class InstalledPluginRoomAccessTests
{
    private static readonly Ulid Plugin = Ulid.NewUlid();
    private static readonly Guid Viewer = Guid.NewGuid();

    private static RealtimeCaller SignedIn() =>
        RealtimeCaller.Member(Viewer, "device-1", new HashSet<string>());

    private static RoomRights RightsWhenResolverSays(PluginAccess answer)
    {
        Mock<IPluginAccessResolver> access = new();
        access.Setup(resolver => resolver.Resolve(Plugin, Viewer)).Returns(answer);

        return new([], [new InstalledPluginRoomAccess(access.Object)]);
    }

    [Theory]
    [InlineData(PluginAccess.Owned)]
    [InlineData(PluginAccess.Shared)]
    public void CanJoin_SignedInUserWithAccess_JoinsTheEventsRoomOfThePlugin(PluginAccess answer)
    {
        RoomRights rights = RightsWhenResolverSays(answer);

        rights.CanJoin(SignedIn(), RoomNames.PluginEvents(Plugin.ToString())).Should().BeTrue();
    }

    [Fact]
    public void CanJoin_UserWithoutAccess_IsRefused()
    {
        RoomRights rights = RightsWhenResolverSays(PluginAccess.None);

        rights.CanJoin(SignedIn(), RoomNames.PluginEvents(Plugin.ToString())).Should().BeFalse();
    }

    [Fact]
    public void CanJoin_GroupGuest_IsRefusedWithoutAskingTheResolver()
    {
        Mock<IPluginAccessResolver> access = new(MockBehavior.Strict);
        RoomRights rights = new([], [new InstalledPluginRoomAccess(access.Object)]);

        rights
            .CanJoin(
                RealtimeCaller.Guest("grant-1", "group-7"),
                RoomNames.PluginEvents(Plugin.ToString())
            )
            .Should()
            .BeFalse();
    }

    [Fact]
    public void CanJoin_PluginIdWithoutARoomName_IsRefused()
    {
        RoomRights rights = RightsWhenResolverSays(PluginAccess.Owned);

        rights.CanJoin(SignedIn(), $"{RoomNames.PluginKind}:{Plugin}").Should().BeFalse();
    }
}
