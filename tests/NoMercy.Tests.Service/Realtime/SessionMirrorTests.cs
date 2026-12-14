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

    private SessionMirror Mirror() => new(_old.Object, _realtime.Object);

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
    public async Task DeviceAndOthersSends_PassThroughToTheOldHubOnly()
    {
        _old.Setup(old => old.SendToDevice("Cast", "videoHub", Owner, "device-1", _data))
            .ReturnsAsync(1);
        _old.Setup(old => old.SendToOthers("Seek", "videoHub", Owner, "connection-1", _data))
            .Returns(Task.CompletedTask);

        int delivered = await Mirror().SendToDevice("Cast", "videoHub", Owner, "device-1", _data);
        await Mirror().SendToOthers("Seek", "videoHub", Owner, "connection-1", _data);

        delivered.Should().Be(1);
        _realtime.VerifyNoOtherCalls();
    }
}
