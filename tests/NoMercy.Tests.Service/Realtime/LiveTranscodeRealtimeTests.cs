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

using NoMercy.Encoder.LiveTranscode;
using NoMercy.Realtime;
using NoMercy.Realtime.Rooms;
using NoMercy.Service.Realtime;

namespace NoMercy.Tests.Service.Realtime;

[Trait("Category", "Unit")]
public sealed class LiveTranscodeRealtimeTests
{
    private sealed record SessionReady(string SessionId, int Segments);

    private readonly Mock<ILiveSessionTransport> _old = new(MockBehavior.Strict);
    private readonly Mock<IRealtimePublisher> _realtime = new();
    private readonly List<string> _order = [];

    public LiveTranscodeRealtimeTests()
    {
        _old.Setup(old =>
                old.SendToClientAsync(
                    It.IsAny<string>(),
                    It.IsAny<object>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Callback(() => _order.Add("old"))
            .Returns(Task.CompletedTask);
        _realtime
            .Setup(realtime =>
                realtime.ToRoom(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<object?>())
            )
            .Callback(() => _order.Add("realtime"))
            .Returns(Task.CompletedTask);
    }

    [Fact]
    public async Task SendToClientAsync_GoesToTheOldHubAndThenToTheSessionsRoomUnderTheMessageTypeName()
    {
        string sessionId = Guid.NewGuid().ToString();
        SessionReady message = new(sessionId, 3);

        await new LiveTranscodeRealtime(_old.Object, _realtime.Object).SendToClientAsync(
            sessionId,
            message,
            CancellationToken.None
        );

        _old.Verify(
            old => old.SendToClientAsync(sessionId, message, CancellationToken.None),
            Times.Once
        );
        _realtime.Verify(
            realtime => realtime.ToRoom(RoomNames.Transcode(sessionId), nameof(SessionReady), message),
            Times.Once
        );
        _realtime.VerifyNoOtherCalls();
        _order.Should().Equal("old", "realtime");
    }

    [Fact]
    public async Task SendToClientAsync_OfOneSession_IsNotSentToAnotherSessionsRoom()
    {
        string sessionId = Guid.NewGuid().ToString();
        string otherSessionId = Guid.NewGuid().ToString();

        await new LiveTranscodeRealtime(_old.Object, _realtime.Object).SendToClientAsync(
            sessionId,
            new SessionReady(sessionId, 1),
            CancellationToken.None
        );

        _realtime.Verify(
            realtime =>
                realtime.ToRoom(
                    RoomNames.Transcode(otherSessionId),
                    It.IsAny<string>(),
                    It.IsAny<object?>()
                ),
            Times.Never
        );
    }
}
