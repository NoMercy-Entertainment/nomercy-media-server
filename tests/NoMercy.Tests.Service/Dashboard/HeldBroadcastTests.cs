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

using NoMercy.Realtime.Rooms;
using NoMercy.Service.Dashboard;

namespace NoMercy.Tests.Service.Dashboard;

[Trait("Category", "Unit")]
public sealed class HeldBroadcastTests
{
    private int _starts;
    private int _stops;
    private bool _running;

    private HeldBroadcast Broadcast() =>
        new(
            () =>
            {
                _starts += 1;
                _running = true;
            },
            () =>
            {
                _stops += 1;
                _running = false;
            },
            () =>
                _running switch
                {
                    true => 1,
                    false => 0,
                }
        );

    [Fact]
    public void TheOldHubAlone_StartsAndStopsIt_AsBefore()
    {
        HeldBroadcast broadcast = Broadcast();

        broadcast.Start();
        broadcast.ActiveSubscribers.Should().Be(1);
        broadcast.Stop();

        _running.Should().BeFalse();
        _stops.Should().Be(1);
    }

    [Fact]
    public void AStopOfTheOldHub_DoesNotCutOffARoomThatIsStillRead()
    {
        HeldBroadcast broadcast = Broadcast();
        IRoomWatcher room = broadcast.For(RoomNames.DashboardResources);

        room.Watched();
        broadcast.Start();
        broadcast.Stop();

        _running.Should().BeTrue();
        _stops.Should().Be(0);

        room.Unwatched();

        _running.Should().BeFalse();
    }

    [Fact]
    public void ARoomThatEmpties_DoesNotCutOffTheOldHub()
    {
        HeldBroadcast broadcast = Broadcast();
        IRoomWatcher room = broadcast.For(RoomNames.DashboardLogs);

        broadcast.Start();
        room.Watched();
        room.Unwatched();

        _running.Should().BeTrue();

        broadcast.Stop();

        _running.Should().BeFalse();
    }

    [Fact]
    public void AStopWithoutAStart_DoesNothing()
    {
        HeldBroadcast broadcast = Broadcast();

        broadcast.Stop();

        _stops.Should().Be(0);
        _starts.Should().Be(0);
    }

    [Fact]
    public void TheWatcher_IsForTheRoomItWasMadeFor()
    {
        Broadcast().For(RoomNames.DashboardLogs).Room.Should().Be(RoomNames.DashboardLogs);
    }
}
