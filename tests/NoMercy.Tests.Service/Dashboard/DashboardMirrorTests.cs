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

using NoMercy.Networking.Messaging;
using NoMercy.Realtime;
using NoMercy.Realtime.Rooms;
using NoMercy.Service.Dashboard;

namespace NoMercy.Tests.Service.Dashboard;

[Trait("Category", "Unit")]
public sealed class DashboardMirrorTests
{
    private const string DashboardHub = "dashboardHub";

    private static readonly Guid Someone = Guid.Parse("00000000-0000-4000-8000-000000000001");

    private readonly Mock<IClientMessenger> _old = new();
    private readonly Mock<IRealtimePublisher> _realtime = new();
    private readonly object _data = new { id = 7 };

    private DashboardMirror Mirror() => new(_old.Object, _realtime.Object);

    private void InRoom(string room, string name, Times times) =>
        _realtime.Verify(realtime => realtime.ToRoom(room, name, _data), times);

    [Theory]
    [InlineData("EncodingStarted", RoomNames.Dashboard)]
    [InlineData("encoder-progress", RoomNames.Dashboard)]
    [InlineData("LibraryScanStarted", RoomNames.Dashboard)]
    [InlineData("PlaybackStarted", RoomNames.Dashboard)]
    [InlineData("ResourceUpdate", RoomNames.DashboardResources)]
    [InlineData("NewLog", RoomNames.DashboardLogs)]
    public async Task AMessageToTheModerators_GoesToItsRoomUnderTheSameName_AfterTheOldSend(
        string name,
        string room
    )
    {
        await Mirror().SendToModerators(name, DashboardHub, _data);

        _old.Verify(old => old.SendToModerators(name, DashboardHub, _data), Times.Once);
        InRoom(room, name, Times.Once());
        _realtime.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task AMessageToEveryDashboardConnection_GoesToEveryoneOnRealtime()
    {
        await Mirror().SendToAll("RefreshPermissions", DashboardHub, _data);

        _old.Verify(old => old.SendToAll("RefreshPermissions", DashboardHub, _data), Times.Once);
        _realtime.Verify(realtime => realtime.ToEveryone("RefreshPermissions", _data), Times.Once);
        _realtime.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task AMessageOfAnotherHub_IsNotSentASecondTime()
    {
        DashboardMirror mirror = Mirror();

        await mirror.SendToModerators("Notify", "socket", _data);
        await mirror.SendToAll("Notify", "videoHub", _data);
        await mirror.SendTo("Notify", DashboardHub, Someone, _data);
        await mirror.SendToDevice("Notify", "videoHub", Someone, "device-1", _data);
        await mirror.SendToOthers("Notify", "videoHub", Someone, "connection-1", _data);

        _old.Verify(old => old.SendToModerators("Notify", "socket", _data), Times.Once);
        _old.Verify(old => old.SendToAll("Notify", "videoHub", _data), Times.Once);
        _old.Verify(old => old.SendTo("Notify", DashboardHub, Someone, _data), Times.Once);
        _old.Verify(
            old => old.SendToDevice("Notify", "videoHub", Someone, "device-1", _data),
            Times.Once
        );
        _old.Verify(
            old => old.SendToOthers("Notify", "videoHub", Someone, "connection-1", _data),
            Times.Once
        );
        _realtime.VerifyNoOtherCalls();
    }
}
