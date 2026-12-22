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

using Moq;
using NoMercy.Authorization;
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Playback;
using NoMercy.Realtime.Rooms;
using NoMercy.Rune.Realtime;
using NoMercy.Tests.Realtime.Fakes;
using Xunit;

namespace NoMercy.Tests.Realtime.Playback;

[Trait("Category", "Unit")]
public sealed class PlaybackRightsTests
{
    private static readonly Guid Me = Guid.NewGuid();

    private readonly Mock<IPlaybackCommands> _commands = new();

    private PlaybackRealtime Feature()
    {
        _commands
            .Setup(commands => commands.Run(It.IsAny<PlaybackKind>(), It.IsAny<PlaybackCall>()))
            .ReturnsAsync(new PlaybackResult(200));

        return new(
            PlaybackKind.Video,
            _commands.Object,
            Mock.Of<IGuestGroupHosts>(),
            new RecordingPublisher()
        );
    }

    private static Envelope Control() =>
        new() { Topic = RoomNames.VideoSession(Me.ToString()), Event = "video.PlaybackCommand" };

    [Fact]
    public async Task Handle_AMemberWithoutPlaybackControl_IsRefusedAControlRequest()
    {
        RealtimeCaller member = RealtimeCaller.Member(
            Me,
            "device-1",
            TestRoles.ViewerWithout(MediaPermissionKeys.PlaybackControl)
        );

        RealtimeReply reply = await Feature().Handle(member, "c-1", Control());

        reply.Status.Should().Be("refused");
        reply.Problem!.Status.Should().Be(403);
        _commands.Verify(
            commands => commands.Run(It.IsAny<PlaybackKind>(), It.IsAny<PlaybackCall>()),
            Times.Never
        );
    }

    [Fact]
    public async Task Handle_AMemberHoldingTheViewerBundle_IsAcceptedAControlRequest()
    {
        RealtimeCaller member = RealtimeCaller.Member(Me, "device-1", TestRoles.Viewer);

        RealtimeReply reply = await Feature().Handle(member, "c-1", Control());

        reply.Status.Should().Be("accepted");
        _commands.Verify(
            commands => commands.Run(It.IsAny<PlaybackKind>(), It.IsAny<PlaybackCall>()),
            Times.Once
        );
    }
}
