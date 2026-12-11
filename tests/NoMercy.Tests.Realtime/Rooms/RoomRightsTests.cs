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

using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Rooms;
using Xunit;

namespace NoMercy.Tests.Realtime.Rooms;

[Trait("Category", "Unit")]
public sealed class RoomRightsTests
{
    private static readonly Guid Me = Guid.Parse("00000000-0000-4000-8000-000000000001");
    private static readonly Guid Other = Guid.Parse("00000000-0000-4000-8000-000000000002");

    private static readonly RealtimeCaller Member = RealtimeCaller.Member(
        Me,
        "device-1",
        isOwner: false
    );
    private static readonly RealtimeCaller Owner = RealtimeCaller.Member(
        Me,
        "device-1",
        isOwner: true
    );
    private static readonly RealtimeCaller Guest = RealtimeCaller.Guest("grant-1", "party-7");

    private sealed class WatchParty : IPluginRoomAccess
    {
        public string PluginId => "watch-party";

        public bool CanJoin(RealtimeCaller caller, string room) =>
            caller.PartyId is not null && room == $"party:{caller.PartyId}";
    }

    private static RoomRights Rights(params IPluginRoomAccess[] plugins) => new(plugins);

    [Fact]
    public void A_member_joins_their_own_user_device_server_and_page_rooms()
    {
        RoomRights rights = Rights();

        rights.CanJoin(Member, RoomNames.User(Me)).Should().BeTrue();
        rights.CanJoin(Member, RoomNames.Device("device-1")).Should().BeTrue();
        rights.CanJoin(Member, RoomNames.Server).Should().BeTrue();
        rights.CanJoin(Member, RoomNames.Page("/pages/home")).Should().BeTrue();
    }

    [Fact]
    public void A_member_cannot_join_another_users_room_or_another_device()
    {
        RoomRights rights = Rights();

        rights.CanJoin(Member, RoomNames.User(Other)).Should().BeFalse();
        rights.CanJoin(Member, RoomNames.Device("device-2")).Should().BeFalse();
    }

    [Fact]
    public void The_dashboard_rooms_need_a_moderator_as_the_old_dashboard_hub_does()
    {
        RoomRights rights = Rights();
        RealtimeCaller moderator = RealtimeCaller.Member(
            Other,
            "device-2",
            isOwner: false,
            isModerator: true
        );
        string[] rooms =
        [
            RoomNames.Dashboard,
            RoomNames.DashboardResources,
            RoomNames.DashboardLogs,
        ];

        foreach (string room in rooms)
        {
            rights.CanJoin(Member, room).Should().BeFalse();
            rights.CanJoin(Guest, room).Should().BeFalse();
            rights.CanJoin(moderator, room).Should().BeTrue();
            rights.CanJoin(Owner, room).Should().BeTrue();
        }
    }

    [Fact]
    public void A_moderator_is_not_the_owner_in_the_owner_rooms()
    {
        RoomRights rights = Rights();
        RealtimeCaller moderator = RealtimeCaller.Member(
            Other,
            "device-2",
            isOwner: false,
            isModerator: true
        );

        rights.CanJoin(moderator, RoomNames.Activity).Should().BeFalse();
        rights.CanJoin(moderator, RoomNames.Ripper).Should().BeFalse();
        rights.CanJoin(moderator, RoomNames.Drives).Should().BeFalse();
    }

    [Fact]
    public void The_activity_room_needs_the_owner()
    {
        RoomRights rights = Rights();

        rights.CanJoin(Member, RoomNames.Activity).Should().BeFalse();
        rights.CanJoin(Owner, RoomNames.Activity).Should().BeTrue();
    }

    [Fact]
    public void An_unknown_room_kind_is_refused()
    {
        Rights().CanJoin(Owner, "nothing:1").Should().BeFalse();
    }

    [Fact]
    public void A_plugin_room_is_refused_without_the_plugins_access_hook()
    {
        Rights()
            .CanJoin(Owner, RoomNames.Plugin("watch-party", "party:party-7"))
            .Should()
            .BeFalse();
    }

    [Fact]
    public void The_plugins_access_hook_decides_a_plugin_room()
    {
        RoomRights rights = Rights(new WatchParty());

        rights.CanJoin(Guest, RoomNames.Plugin("watch-party", "party:party-7")).Should().BeTrue();
        rights.CanJoin(Guest, RoomNames.Plugin("watch-party", "party:party-8")).Should().BeFalse();
    }

    [Fact]
    public void A_guest_joins_only_its_own_party_rooms()
    {
        RoomRights rights = Rights(new WatchParty());

        rights.CanJoin(Guest, RoomNames.Server).Should().BeFalse();
        rights.CanJoin(Guest, RoomNames.Page("/pages/home")).Should().BeFalse();
        rights.CanJoin(Guest, RoomNames.User(Me)).Should().BeFalse();
    }
}
