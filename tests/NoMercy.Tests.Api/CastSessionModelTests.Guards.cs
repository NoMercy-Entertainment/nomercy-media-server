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

using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using NoMercy.Api.Hubs;
using NoMercy.Api.Services.Music;
using NoMercy.Api.Services.Video;
using NoMercy.Networking.Messaging;
using NoMercy.Setup.Cast;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;

namespace NoMercy.Tests.Api;

public partial class CastSessionModelTests
{
    private const string TenMinutes = "00:10:00";

    private VideoPlayerState VideoSession() =>
        factory.Services.GetRequiredService<VideoPlayerStateManager>().GetState(UserId)!;

    private MusicPlayerState MusicSession() =>
        factory.Services.GetRequiredService<MusicPlayerStateManager>().GetState(UserId)!;

    private void SetItemLength(Kind kind)
    {
        if (kind == Kind.Video)
            VideoSession().CurrentItem!.Duration = TenMinutes;
        else
            MusicSession().CurrentItem!.Duration = TenMinutes;
    }

    private static string? Status(JsonElement result) =>
        result.TryGetProperty("status", out JsonElement status) ? status.GetString() : null;

    [Fact(
        DisplayName = "cast-behavior 23: a device that does not play writes no progress for the item"
    )]
    public async Task TimeReport_FromADeviceThatDoesNotPlay_WritesNothing()
    {
        await ForgetMovieProgressAsync();
        (Actor phone, Actor tv) = await TwoDevicesAsync(Kind.Video);
        await StartAsync(Kind.Video, tv);
        await ReportTimeAsync(Kind.Video, tv, 300);

        JsonElement result = await ReportTimeAsync(Kind.Video, phone, 40);

        (await SavedMovieTimesAsync()).Should().Equal(300);
        result.GetProperty("ok").GetBoolean().Should().BeTrue();
        Status(result).Should().Be("not_the_player");
    }

    [Fact(
        DisplayName = "cast-behavior 23: the old device's last report around a hand-over still counts"
    )]
    public async Task TimeReport_FromTheOldDeviceRightAfterAHandOver_IsSaved()
    {
        await ForgetMovieProgressAsync();
        (Actor phone, Actor tv) = await TwoDevicesAsync(Kind.Video);
        await StartAsync(Kind.Video, tv);
        await ReportTimeAsync(Kind.Video, tv, 300);
        await ChangeDeviceAsync(tv, phone);

        await ReportTimeAsync(Kind.Video, tv, 320);

        (await SavedMovieTimesAsync()).Should().Equal(320);
    }

    [Fact(
        DisplayName = "cast-behavior 23: a late report of the old device writes nothing any more"
    )]
    public async Task TimeReport_FromTheOldDeviceLongAfterAHandOver_WritesNothing()
    {
        await ForgetMovieProgressAsync();
        (Actor phone, Actor tv) = await TwoDevicesAsync(Kind.Video);
        await StartAsync(Kind.Video, tv);
        await ReportTimeAsync(Kind.Video, tv, 300);
        await ChangeDeviceAsync(tv, phone);
        VideoSession().DeviceChangedAt = DateTime.MinValue;

        await ReportTimeAsync(Kind.Video, tv, 900);

        (await SavedMovieTimesAsync()).Should().Equal(300);
    }

    [Fact(
        DisplayName = "cast-behavior 23: a device that plays something else still saves its place"
    )]
    public async Task TimeReport_ForAnotherItemThanTheSession_IsSaved()
    {
        await ForgetMovieProgressAsync();
        (Actor phone, Actor tv) = await TwoDevicesAsync(Kind.Video);
        await StartAsync(Kind.Video, tv);
        VideoSession().CurrentItem!.VideoId = Ulid.NewUlid();

        await ReportTimeAsync(Kind.Video, phone, 40);

        (await SavedMovieTimesAsync()).Should().Equal(40);
    }

    [Theory(DisplayName = "cast-behavior 35: a sender clock that runs behind is not trusted")]
    [InlineData(-60)]
    [InlineData(-10)]
    [InlineData(10)]
    [InlineData(60)]
    public async Task ReportPositionAt_FromASkewedClock_IsStampedOnArrival(int minutes)
    {
        (Actor _, Actor tv) = await TwoDevicesAsync(Kind.Music);
        await StartAsync(Kind.Music, tv);
        MusicSession().IgnoreCurrentTimeUntil = DateTime.MinValue;
        long before = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        await InvokeAsync(
            tv,
            "ReportPositionAtCommand",
            30_000,
            before + (long)TimeSpan.FromMinutes(minutes).TotalMilliseconds
        );

        MusicSession()
            .PositionCapturedAtMs.Should()
            .BeInRange(before, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
    }

    [Theory(DisplayName = "cast-behavior 17: a seek past the end or before the start stops there")]
    [InlineData(Kind.Video, 5_000, 600)]
    [InlineData(Kind.Video, -30, 0)]
    [InlineData(Kind.Music, 5_000, 600)]
    [InlineData(Kind.Music, -30, 0)]
    public async Task Seek_OutsideTheItem_IsLimitedToItsLength(Kind kind, int asked, int lands)
    {
        (Actor phone, Actor tv) = await TwoDevicesAsync(kind);
        await StartAsync(kind, tv);
        SetItemLength(kind);
        await SeekAsync(phone, 60);

        JsonElement result = await SeekAsync(phone, asked);

        result.GetProperty("ok").GetBoolean().Should().BeTrue($"{result}");
        View(kind).TimeMs.Should().BeInRange(lands * 1000, lands * 1000 + PlayingClockAllowanceMs);
    }

    [Fact(DisplayName = "cast-behavior 17: a jump forward past the end stops at the end")]
    public async Task Forward_PastTheEnd_IsLimitedToTheLength()
    {
        (Actor phone, Actor tv) = await TwoDevicesAsync(Kind.Video);
        await StartAsync(Kind.Video, tv);
        SetItemLength(Kind.Video);
        await SeekAsync(phone, 590);

        await CommandAsync(phone, "forward", 60);

        View(Kind.Video).TimeMs.Should().BeInRange(600_000, 600_000 + PlayingClockAllowanceMs);
    }

    [Theory(DisplayName = "cast-behavior 32: a command without a session says so")]
    [InlineData(Kind.Video)]
    [InlineData(Kind.Music)]
    public async Task Command_WithoutASession_CarriesACode(Kind kind)
    {
        (Actor phone, Actor _) = await TwoDevicesAsync(kind);
        ClearSessions();

        JsonElement result = await CommandAsync(phone, "pause");

        result.GetProperty("ok").GetBoolean().Should().BeTrue();
        Status(result).Should().Be("no_session");
    }

    [Fact(DisplayName = "cast-behavior 32: a track start without a queue says so")]
    public async Task StartTrack_WithoutASession_CarriesACode()
    {
        (Actor phone, Actor _) = await TwoDevicesAsync(Kind.Music);

        JsonElement result = await StartTrackAsync(phone, NoMercyApiFactory.TrackId1);

        result.GetProperty("ok").GetBoolean().Should().BeTrue();
        Status(result).Should().Be("no_session");
    }

    [Fact(DisplayName = "cast-behavior 20: a track that left the queue says so")]
    public async Task StartTrack_ThatIsNotInTheQueue_CarriesACode()
    {
        (Actor phone, Actor tv) = await TwoDevicesAsync(Kind.Music);
        await StartAsync(Kind.Music, tv);
        MusicSession().Playlist.Clear();
        MusicSession().Backlog.Clear();

        JsonElement result = await StartTrackAsync(phone, NoMercyApiFactory.TrackId2);

        Status(result).Should().Be("not_in_queue");
        MusicSession().CurrentItem!.Id.Should().Be(NoMercyApiFactory.TrackId1);
    }

    // For type "track" the hub takes the track id in the list id argument.
    private static Task<JsonElement> StartTrackAsync(Actor caller, Guid trackId) =>
        InvokeAsync(caller, "StartPlaybackCommand", "track", trackId, trackId);

    [Fact(DisplayName = "cast-behavior 18: a skip the queue does not allow says so")]
    public async Task Next_WhenNotAllowed_CarriesACode()
    {
        (Actor phone, Actor tv) = await TwoDevicesAsync(Kind.Music);
        await StartAsync(Kind.Music, tv);
        MusicSession().Actions.Disallows.Next = true;

        JsonElement result = await CommandAsync(phone, "next");

        Status(result).Should().Be("not_allowed");
    }

    [Theory(DisplayName = "cast-behavior 4: a TV that could not be launched is told to the user")]
    [InlineData(CastLaunchOutcome.NoAddress, "cast_target_unreachable")]
    [InlineData(CastLaunchOutcome.NoReceiver, "cast_target_unreachable")]
    [InlineData(CastLaunchOutcome.Failed, "cast_start_failed")]
    public async Task CastLaunch_ThatFails_IsSentWithACode(CastLaunchOutcome outcome, string code)
    {
        Mock<IClientMessenger> messenger = new();
        Guid userId = Guid.NewGuid();

        await CastLaunchNotice.SendAsync(messenger.Object, "videoHub", userId, "tv-1", outcome);

        messenger.Verify(
            sender =>
                sender.SendTo(
                    "CastLaunchFailed",
                    "videoHub",
                    userId,
                    It.Is<CastLaunchFailureDto>(dto =>
                        dto.DeviceId == "tv-1" && dto.ErrorCode == code
                    )
                ),
            Times.Once
        );
    }

    [Theory(DisplayName = "cast-behavior 4: a launch that was not needed tells nothing")]
    [InlineData(CastLaunchOutcome.Launched)]
    [InlineData(CastLaunchOutcome.SkippedLive)]
    [InlineData(CastLaunchOutcome.SkippedRecent)]
    public async Task CastLaunch_ThatDidNotFail_SendsNothing(CastLaunchOutcome outcome)
    {
        Mock<IClientMessenger> messenger = new();

        await CastLaunchNotice.SendAsync(
            messenger.Object,
            "videoHub",
            Guid.NewGuid(),
            "tv-1",
            outcome
        );

        messenger.VerifyNoOtherCalls();
    }
}
