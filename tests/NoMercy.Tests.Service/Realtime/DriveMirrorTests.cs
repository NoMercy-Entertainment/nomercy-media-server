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
using NoMercy.Service.Realtime;

namespace NoMercy.Tests.Service.Realtime;

[Trait("Category", "Unit")]
public sealed class DriveMirrorTests
{
    private const string DriveState = "DriveState";
    private readonly Mock<IClientMessenger> _old = new();
    private readonly Mock<IRealtimePublisher> _realtime = new();
    private readonly object _data = new { drive = "/dev/sr0" };

    private DriveMirror Mirror() => new(_old.Object, _realtime.Object);

    [Theory]
    [InlineData("ripperHub", RoomNames.Ripper)]
    [InlineData("drivesHub", RoomNames.Drives)]
    public async Task ADriveMessage_GoesToItsRoomUnderTheSameName_AfterTheOldSend(
        string hub,
        string room
    )
    {
        await Mirror().SendToAll(DriveState, hub, _data);

        _old.Verify(old => old.SendToAll(DriveState, hub, _data), Times.Once);
        _realtime.Verify(realtime => realtime.ToRoom(room, DriveState, _data), Times.Once);
        _realtime.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task AMessageOfAnotherHub_IsNotSentASecondTime()
    {
        await Mirror().SendToAll(DriveState, "dashboardHub", _data);

        _old.Verify(old => old.SendToAll(DriveState, "dashboardHub", _data), Times.Once);
        _realtime.VerifyNoOtherCalls();
    }
}
