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

using NoMercy.PluginSdk.Abstractions;
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Rooms;
using Xunit;

namespace NoMercy.Tests.Realtime.Rooms;

[Trait("Category", "Unit")]
public sealed class GuestPermissionRoomRightsTests
{
    private static readonly RealtimeCaller EverythingGranted = RealtimeCaller.Guest(
        "grant-1",
        "party-7",
        GuestPermission.Grantable
    );

    [Theory]
    [InlineData(RoomNames.Dashboard)]
    [InlineData(RoomNames.DashboardResources)]
    [InlineData(RoomNames.DashboardLogs)]
    [InlineData(RoomNames.Ripper)]
    [InlineData(RoomNames.Drives)]
    [InlineData(RoomNames.Activity)]
    public void A_guest_holding_every_permission_never_joins_a_moderator_or_owner_room(string room)
    {
        new RoomRights([]).CanJoin(EverythingGranted, room).Should().BeFalse();
    }
}
