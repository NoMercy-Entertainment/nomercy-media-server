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

using NoMercy.Database.Models.Users;
using NoMercy.Realtime;
using NoMercy.Realtime.Rooms;
using NoMercy.Rune;
using NoMercy.Service.Activity;

namespace NoMercy.Tests.Service.Realtime;

[Trait("Category", "Unit")]
public sealed class ActivityRealtimeDataTests
{
    [Fact]
    public async Task BroadcastAsync_AStoredRow_GoesToTheActivityRoomAndActivityLogChangeGoesToEveryone()
    {
        Mock<IRealtimePublisher> realtime = new();
        Mock<IChangePublisher> changes = new();
        List<string> told = [];
        changes
            .Setup(value => value.ToEveryone(It.IsAny<Change>()))
            .Callback<Change>(change => told.AddRange(change.Changed ?? []))
            .Returns(Task.CompletedTask);
        ActivityLog row = new() { Category = ActivityCategory.Playback, Time = DateTime.UnixEpoch };

        await new ActivityRealtime(realtime.Object, changes.Object).BroadcastAsync(row);

        realtime.Verify(
            value => value.ToRoom(RoomNames.Activity, ActivityRealtime.Event, row),
            Times.Once
        );
        told.Should().Equal(nameof(ActivityLog));
    }
}
