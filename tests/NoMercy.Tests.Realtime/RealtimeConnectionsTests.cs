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

using NoMercy.Realtime;
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Rooms;
using NoMercy.Tests.Realtime.Fakes;
using Xunit;

namespace NoMercy.Tests.Realtime;

[Trait("Category", "Unit")]
public sealed class RealtimeConnectionsTests
{
    private static readonly Guid Me = Guid.Parse("00000000-0000-4000-8000-000000000001");

    private readonly CountedWatcher _watcher = new();
    private readonly RealtimeConnections _connections;

    public RealtimeConnectionsTests()
    {
        _connections = new([_watcher]);
    }

    private void Open(string connectionId) =>
        OpenConnection.Of(
            _connections,
            connectionId,
            RealtimeCaller.Member(Me, null, TestRoles.ManagerAndViewer)
        );

    [Fact]
    public void TheFirstConnectionInARoom_TellsItsWatcher_TheSecondDoesNot()
    {
        Open("connection-1");
        Open("connection-2");

        _connections.Joined("connection-1", RoomNames.DashboardResources);
        _connections.Joined("connection-2", RoomNames.DashboardResources);
        _connections.Joined("connection-1", RoomNames.DashboardResources);

        _watcher.Watches.Should().Be(1);
        _watcher.Unwatches.Should().Be(0);
    }

    [Fact]
    public void OnlyTheLastConnectionThatLeaves_TellsTheWatcher()
    {
        Open("connection-1");
        Open("connection-2");
        _connections.Joined("connection-1", RoomNames.DashboardResources);
        _connections.Joined("connection-2", RoomNames.DashboardResources);

        _connections.Left("connection-1", RoomNames.DashboardResources);

        _watcher.Unwatches.Should().Be(0);

        _connections.Left("connection-2", RoomNames.DashboardResources);

        _watcher.Unwatches.Should().Be(1);
    }

    [Fact]
    public void AConnectionThatCloses_LeavesItsRooms()
    {
        Open("connection-1");
        _connections.Joined("connection-1", RoomNames.DashboardResources);

        _connections.Close("connection-1");

        _watcher.Unwatches.Should().Be(1);
    }

    [Fact]
    public void AnotherRoom_DoesNotReachTheWatcher()
    {
        Open("connection-1");

        _connections.Joined("connection-1", RoomNames.Dashboard);
        _connections.Left("connection-1", RoomNames.Dashboard);
        _connections.Left("connection-1", RoomNames.DashboardResources);

        _watcher.Watches.Should().Be(0);
        _watcher.Unwatches.Should().Be(0);
    }
}
