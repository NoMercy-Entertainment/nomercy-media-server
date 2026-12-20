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
public sealed class SessionMirrorTests
{
    private static readonly Guid Owner = Guid.Parse("00000000-0000-4000-8000-000000000001");

    private readonly Mock<IClientMessenger> _old = new(MockBehavior.Strict);
    private readonly Mock<IRealtimePublisher> _realtime = new();
    private readonly List<string> _order = [];
    private readonly object _data = new { state = "playing" };

    public SessionMirrorTests()
    {
        _old.Setup(old => old.SendTo(It.IsAny<string>(), It.IsAny<string>(), Owner, _data))
            .Callback(() => _order.Add("old"))
            .Returns(Task.CompletedTask);
        _realtime
            .Setup(realtime => realtime.ToRoom(It.IsAny<string>(), It.IsAny<string>(), _data))
            .Callback(() => _order.Add("realtime"))
            .Returns(Task.CompletedTask);
    }

    private readonly ConnectedClients _oldConnections = new();
    private readonly List<string> _realtimeDevices = [];

    private SessionMirror Mirror() =>
        new(_old.Object, _realtime.Object, _oldConnections, _ => _realtimeDevices);

    [Theory]
    [InlineData("MusicPlayerState", "musicHub")]
    [InlineData("ChangeDevice", "musicHub")]
    [InlineData("ConnectedDevicesState", "musicHub")]
    public async Task SendTo_OnTheMusicHub_GoesToTheUsersMusicSessionRoomAfterTheOldSend(
        string name,
        string hub
    )
    {
        await Mirror().SendTo(name, hub, Owner, _data);

        _old.Verify(old => old.SendTo(name, hub, Owner, _data), Times.Once);
        _realtime.Verify(
            realtime => realtime.ToRoom(RoomNames.MusicSession(Owner.ToString()), name, _data),
            Times.Once
        );
        _order.Should().Equal("old", "realtime");
    }

    [Fact]
    public async Task SendTo_OnTheVideoHub_GoesToTheUsersVideoSessionRoom()
    {
        await Mirror().SendTo("VideoPlayerState", "videoHub", Owner, _data);

        _realtime.Verify(
            realtime =>
                realtime.ToRoom(RoomNames.VideoSession(Owner.ToString()), "VideoPlayerState", _data),
            Times.Once
        );
        _realtime.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SendTo_OnAnotherHub_IsNotSentOnRealtime()
    {
        await Mirror().SendTo("Notify", "dashboardHub", Owner, _data);

        _old.Verify(old => old.SendTo("Notify", "dashboardHub", Owner, _data), Times.Once);
        _realtime.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SendToDevice_OnTheVideoHub_GoesToThatDevicesRoomAndAnswersTheOldCount()
    {
        _old.Setup(old => old.SendToDevice("Cast", "videoHub", Owner, "device-1", _data))
            .ReturnsAsync(1);

        int delivered = await Mirror().SendToDevice("Cast", "videoHub", Owner, "device-1", _data);

        delivered.Should().Be(1);
        _realtime.Verify(realtime => realtime.ToDevice("device-1", "Cast", _data), Times.Once);
        _realtime.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SendToDevice_OnAnotherHub_IsNotSentOnRealtime()
    {
        _old.Setup(old => old.SendToDevice("Cast", "dashboardHub", Owner, "device-1", _data))
            .ReturnsAsync(0);

        await Mirror().SendToDevice("Cast", "dashboardHub", Owner, "device-1", _data);

        _realtime.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SendToOthers_GoesToEveryRealtimeDeviceButTheSendersOwn()
    {
        _old.Setup(old => old.SendToOthers("Seek", "videoHub", Owner, "connection-1", _data))
            .Returns(Task.CompletedTask);
        _oldConnections.Clients["connection-1"] = new() { DeviceId = "device-sender", Sub = Owner };
        _realtimeDevices.AddRange(["device-sender", "device-tv", "device-phone"]);

        await Mirror().SendToOthers("Seek", "videoHub", Owner, "connection-1", _data);

        _old.Verify(old => old.SendToOthers("Seek", "videoHub", Owner, "connection-1", _data));
        _realtime.Verify(realtime => realtime.ToDevice("device-tv", "Seek", _data), Times.Once);
        _realtime.Verify(realtime => realtime.ToDevice("device-phone", "Seek", _data), Times.Once);
        _realtime.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SendToOthers_WhenTheSendersConnectionIsGone_GoesToEveryRealtimeDevice()
    {
        _old.Setup(old => old.SendToOthers("Seek", "musicHub", Owner, "connection-gone", _data))
            .Returns(Task.CompletedTask);
        _realtimeDevices.AddRange(["device-tv", "device-phone"]);

        await Mirror().SendToOthers("Seek", "musicHub", Owner, "connection-gone", _data);

        _realtime.Verify(realtime => realtime.ToDevice("device-tv", "Seek", _data), Times.Once);
        _realtime.Verify(realtime => realtime.ToDevice("device-phone", "Seek", _data), Times.Once);
    }

    [Theory]
    [InlineData("videoHub")]
    [InlineData("musicHub")]
    public async Task SendToAll_OnAVideoOrMusicHub_GoesToEveryoneOnRealtimeAfterTheOldSend(
        string hub
    )
    {
        _old.Setup(old => old.SendToAll("RefreshLibrary", hub, _data))
            .Callback(() => _order.Add("old"))
            .Returns(Task.CompletedTask);
        _realtime
            .Setup(realtime => realtime.ToEveryone("RefreshLibrary", _data))
            .Callback(() => _order.Add("realtime"))
            .Returns(Task.CompletedTask);

        await Mirror().SendToAll("RefreshLibrary", hub, _data);

        _realtime.Verify(realtime => realtime.ToEveryone("RefreshLibrary", _data), Times.Once);
        _realtime.VerifyNoOtherCalls();
        _order.Should().Equal("old", "realtime");
    }

    [Fact]
    public async Task SendToAll_OfANotification_IsLeftToNotifyRealtime()
    {
        _old.Setup(old => old.SendToAll(NotifyRealtime.Event, "videoHub", _data))
            .Returns(Task.CompletedTask);

        await Mirror().SendToAll(NotifyRealtime.Event, "videoHub", _data);

        _old.Verify(old => old.SendToAll(NotifyRealtime.Event, "videoHub", _data), Times.Once);
        _realtime.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SendToAll_OnAnotherHub_IsNotSentOnRealtime()
    {
        _old.Setup(old => old.SendToAll("DriveState", "ripperHub", _data))
            .Returns(Task.CompletedTask);

        await Mirror().SendToAll("DriveState", "ripperHub", _data);

        _realtime.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task SendToOthers_OnAnotherHub_IsNotSentOnRealtime()
    {
        _old.Setup(old => old.SendToOthers("Seek", "dashboardHub", Owner, "connection-1", _data))
            .Returns(Task.CompletedTask);
        _realtimeDevices.Add("device-tv");

        await Mirror().SendToOthers("Seek", "dashboardHub", Owner, "connection-1", _data);

        _realtime.VerifyNoOtherCalls();
    }
}
