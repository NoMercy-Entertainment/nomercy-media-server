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

using FluentAssertions;
using Moq;
using NoMercy.Api.DTOs.Music;
using NoMercy.Api.Services.Music;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Models.Users;
using NoMercy.Networking.Messaging;
using Xunit;

namespace NoMercy.Tests.Api.Services.Music;

/// <summary>
/// A player that plays a crossfade, or a file a plugin supplied for the join,
/// reports no position while it does: the track it would report is not what
/// sounds. The crossfade it started is its sign of life until that crossfade's
/// own deadline, the fade plus five seconds (#695).
/// </summary>
[Trait("Category", "Unit")]
public sealed class MusicCrossfadeLivenessTests : IDisposable
{
    private const string Device = "phone";
    private const int ThirtySeconds = 30_000;

    private readonly User _user = new() { Id = Guid.NewGuid(), Name = "listener" };
    private readonly MusicPlayerStateManager _states = new();
    private readonly Mock<IClientMessenger> _messenger = new();
    private readonly MusicPlaybackService _service;
    private readonly TaskCompletionSource _untilTheTestEnds = new();
    private readonly DateTime _testStartedAt = DateTime.UtcNow;

    private readonly PlaylistTrackDto _playing = Track("playing");
    private readonly PlaylistTrackDto _next = Track("next");

    public MusicCrossfadeLivenessTests()
    {
        _messenger
            .Setup(clients =>
                clients.SendTo(
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<Guid>(),
                    It.IsAny<object?>()
                )
            )
            .Returns(Task.CompletedTask);
        _service = new(_states, Mock.Of<IServiceProvider>(), _messenger.Object, new());

        // A completed crossfade starts the 100 ms tick. Holding the state lock
        // for the whole test keeps that tick from touching the state.
        _ = _service.WithStateLockAsync(_user.Id, () => _untilTheTestEnds.Task);
    }

    public void Dispose()
    {
        _service.RemoveTimer(_user.Id);
        _untilTheTestEnds.TrySetResult();
    }

    [Fact]
    public void A_thirty_second_crossfade_without_a_report_keeps_the_session()
    {
        MusicPlayerState state = PlayingAndLastReportedJustNow();

        _service.StartCrossfade(_user.Id, Device, ThirtySeconds);

        MusicPlaybackService
            .IsActiveDeviceStale(state, Later(ThirtySeconds))
            .Should()
            .BeFalse("the player is still inside the crossfade it announced");
    }

    [Fact]
    public void Starting_the_crossfade_is_itself_a_sign_of_life()
    {
        MusicPlayerState state = PlayingAndLastReportedJustNow();
        state.LastActiveHeartbeatUtc = DateTime.UtcNow.AddSeconds(-14);

        DateTime startedAt = DateTime.UtcNow;
        _service.StartCrossfade(_user.Id, Device, ThirtySeconds);

        state.LastActiveHeartbeatUtc.Should().BeOnOrAfter(startedAt);
    }

    /// <summary>
    /// A player that sends CrossfadeStartCommand and then disappears is still
    /// found: alive up to the fade plus five seconds, gone right after. No
    /// session outlives that deadline without a word from its player.
    /// </summary>
    [Theory]
    [InlineData(ThirtySeconds + 4_500, false)]
    [InlineData(ThirtySeconds + 5_500, true)]
    [InlineData(10 * 60_000, true)]
    public void A_player_that_vanishes_after_starting_a_crossfade_ends_the_session_at_its_deadline(
        int millisecondsLater,
        bool stale
    )
    {
        MusicPlayerState state = PlayingAndLastReportedJustNow();

        _service.StartCrossfade(_user.Id, Device, ThirtySeconds);

        // Alive counts from before the crossfade and gone from after it, so a slow machine changes neither.
        DateTime checkedAt = stale switch
        {
            true => Later(millisecondsLater),
            false => AfterTestStart(millisecondsLater),
        };
        MusicPlaybackService.IsActiveDeviceStale(state, checkedAt).Should().Be(stale);
    }

    /// <summary>The longest fade the hub accepts holds no longer than its own deadline.</summary>
    [Fact]
    public void The_longest_crossfade_ends_the_session_once_its_deadline_has_passed()
    {
        MusicPlayerState state = PlayingAndLastReportedJustNow();

        _service.StartCrossfade(_user.Id, Device, 600_000);

        MusicPlaybackService.IsActiveDeviceStale(state, AfterTestStart(604_000)).Should().BeFalse();
        MusicPlaybackService.IsActiveDeviceStale(state, Later(606_000)).Should().BeTrue();
    }

    [Fact]
    public void A_short_crossfade_that_never_completes_changes_nothing()
    {
        MusicPlayerState state = PlayingAndLastReportedJustNow();

        _service.StartCrossfade(_user.Id, Device, 3000);

        MusicPlaybackService.IsActiveDeviceStale(state, Later(10_000)).Should().BeFalse();
        MusicPlaybackService.IsActiveDeviceStale(state, Later(15_500)).Should().BeTrue();
    }

    /// <summary>
    /// Only the active device's own crossfade holds the session. Another
    /// device that sends CrossfadeStart must not keep a dead player alive.
    /// </summary>
    [Fact]
    public void A_crossfade_started_by_another_device_does_not_hold_the_session()
    {
        MusicPlayerState state = PlayingAndLastReportedJustNow();

        _service.StartCrossfade(_user.Id, "tv", ThirtySeconds);

        MusicPlaybackService.IsActiveDeviceStale(state, Later(15_500)).Should().BeTrue();
    }

    [Fact]
    public void The_hold_ends_when_the_active_device_changes()
    {
        MusicPlayerState state = PlayingAndLastReportedJustNow();
        _service.StartCrossfade(_user.Id, Device, ThirtySeconds);

        state.DeviceId = "tv";
        state.LastActiveHeartbeatUtc = DateTime.UtcNow;

        MusicPlaybackService.IsActiveDeviceStale(state, Later(15_500)).Should().BeTrue();
    }

    /// <summary>
    /// The completion of a long crossfade is the first word from the player
    /// since the crossfade began. It proves life, also when the server could
    /// not use the track it names and leaves the advance to its own tick.
    /// </summary>
    [Fact]
    public async Task A_completion_after_a_long_crossfade_is_a_sign_of_life()
    {
        MusicPlayerState state = PlayingAndLastReportedJustNow();
        _service.StartCrossfade(_user.Id, Device, ThirtySeconds);
        state.LastActiveHeartbeatUtc = DateTime.UtcNow.AddMilliseconds(-ThirtySeconds);

        MusicCrossfadeCompletion completion = await _service.CompleteCrossfade(
            _user,
            Device,
            Guid.NewGuid()
        );

        completion.Should().Be(MusicCrossfadeCompletion.UnknownTrack);
        MusicPlaybackService.IsActiveDeviceStale(state, DateTime.UtcNow).Should().BeFalse();
    }

    [Fact]
    public async Task A_completed_long_crossfade_keeps_the_session_on_the_new_track()
    {
        MusicPlayerState state = PlayingAndLastReportedJustNow();
        _service.StartCrossfade(_user.Id, Device, ThirtySeconds);
        state.LastActiveHeartbeatUtc = DateTime.UtcNow.AddMilliseconds(-ThirtySeconds);

        await _service.CompleteCrossfade(_user, Device, _next.Id, 20_000);

        state.CurrentItem.Should().BeSameAs(_next);
        MusicPlaybackService.IsActiveDeviceStale(state, DateTime.UtcNow).Should().BeFalse();
    }

    /// <summary>A player that goes on reporting during a crossfade works as it always did.</summary>
    [Fact]
    public void Reports_during_a_crossfade_keep_working()
    {
        MusicPlayerState state = PlayingAndLastReportedJustNow();
        _service.StartCrossfade(_user.Id, Device, ThirtySeconds);

        DateTime reportedAt = DateTime.UtcNow;
        MusicPlaybackService.TryRefreshHeartbeat(state, Device).Should().BeTrue();
        state.LastActiveHeartbeatUtc.Should().BeOnOrAfter(reportedAt);
    }

    private static DateTime Later(int milliseconds) =>
        DateTime.UtcNow.AddMilliseconds(milliseconds);

    private DateTime AfterTestStart(int milliseconds) =>
        _testStartedAt.AddMilliseconds(milliseconds);

    private MusicPlayerState PlayingAndLastReportedJustNow()
    {
        MusicPlayerState state = new()
        {
            CurrentItem = _playing,
            Playlist = [_next],
            PlayState = true,
            DeviceId = Device,
            ActiveDeviceProvenAlive = true,
            LastActiveHeartbeatUtc = DateTime.UtcNow,
            CrossfadeSignalSent = true,
        };
        state.SetPosition(178_000);
        _states.UpdateState(_user.Id, state);

        return state;
    }

    private static PlaylistTrackDto Track(string name) =>
        new(
            new Track
            {
                Id = Guid.NewGuid(),
                Name = name,
                Duration = "180",
                Filename = $"{name}.mp3",
                Folder = "/music/",
                FolderId = Ulid.NewUlid(),
            },
            "US"
        );
}
