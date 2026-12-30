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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NoMercy.Api.Services.Music;
using NoMercy.Api.Services.Video;
using NoMercy.Database;
using NoMercy.Database.Models.Users;
using Xunit;

namespace NoMercy.Tests.Api;

// The cast behaviors list (cast-behavior ids) as the session hubs see them.
public partial class CastSessionModelTests
{
    public static TheoryData<Kind, bool> StopperCases =>
        new()
        {
            { Kind.Video, true },
            { Kind.Video, false },
            { Kind.Music, true },
            { Kind.Music, false },
        };

    private bool Playing(Kind kind) =>
        kind == Kind.Video
            ? factory
                .Services.GetRequiredService<VideoPlayerStateManager>()
                .GetState(UserId)
                ?.PlayState
                ?? false
            : factory
                .Services.GetRequiredService<MusicPlayerStateManager>()
                .GetState(UserId)
                ?.PlayState
                ?? false;

    private static Task<JsonElement> CommandAsync(
        Actor caller,
        string? command,
        object? data = null
    ) => InvokeAsync(caller, "PlaybackCommand", command, data);

    private async Task ShouldBeAtAsync(Kind kind, string tvId, int seconds)
    {
        await SettleAsync(() => View(kind).TimeMs >= seconds * 1000, TestDeadlines.SafetyNet);
        View(kind).Active.Should().Be(tvId);
        View(kind)
            .TimeMs.Should()
            .BeInRange(seconds * 1000, seconds * 1000 + PlayingClockAllowanceMs);
    }

    [Theory(DisplayName = "cast-behavior 16: every device drives the session that stays on the TV")]
    [InlineData(Kind.Video)]
    [InlineData(Kind.Music)]
    public async Task Commands_FromSenderTvAndSecondSender_ApplyToTheTvSession(Kind kind)
    {
        (Actor phone, Actor tv) = await TwoDevicesAsync(kind);
        Actor browser = await ConnectAsync(kind, "browser");
        await StartAsync(kind, tv);

        await CommandAsync(phone, "pause");
        Playing(kind).Should().BeFalse();
        await CommandAsync(browser, "play");
        Playing(kind).Should().BeTrue();
        await SeekAsync(browser, 90);
        await CommandAsync(tv, "pause");
        Playing(kind).Should().BeFalse();

        await ShouldBeAtAsync(kind, tv.DeviceId, 90);
    }

    [Theory(DisplayName = "cast-behavior 16: commands at the same moment keep one session")]
    [InlineData(Kind.Video)]
    [InlineData(Kind.Music)]
    public async Task Commands_SentAtTheSameMoment_AreAcceptedAndTheTvKeepsTheSession(Kind kind)
    {
        (Actor phone, Actor tv) = await TwoDevicesAsync(kind);
        Actor browser = await ConnectAsync(kind, "browser");
        await StartAsync(kind, tv);

        JsonElement[] results = await Task.WhenAll(
            CommandAsync(phone, "pause"),
            SeekAsync(browser, 200),
            CommandAsync(tv, "pause")
        );

        results.Should().OnlyContain(result => result.GetProperty("ok").GetBoolean());
        View(kind).HasItem.Should().BeTrue();
        Playing(kind).Should().BeFalse("both pauses count, whatever order they land in");
        await ShouldBeAtAsync(kind, tv.DeviceId, 200);
    }

    [Theory(DisplayName = "cast-behavior 17: ten seeks in a row end on the last one")]
    [InlineData(Kind.Video)]
    [InlineData(Kind.Music)]
    public async Task Seek_TenTimesInARow_EndsOnTheLastPosition(Kind kind)
    {
        (Actor phone, Actor tv) = await TwoDevicesAsync(kind);
        await StartAsync(kind, tv);

        for (int step = 1; step <= 10; step++)
            await SeekAsync(phone, step * 10);

        await ShouldBeAtAsync(kind, tv.DeviceId, 100);
    }

    [Theory(DisplayName = "cast-behavior 36: stop from either side ends the session for both")]
    [MemberData(nameof(StopperCases))]
    public async Task Stop_FromEitherSide_LeavesNothingPlaying(Kind kind, bool fromPhone)
    {
        (Actor phone, Actor tv) = await TwoDevicesAsync(kind);
        await StartAsync(kind, tv);

        await CommandAsync(fromPhone ? phone : tv, "stop");

        View(kind).HasItem.Should().BeFalse();
        Playing(kind).Should().BeFalse();
        View(kind).Active.Should().NotBe(phone.DeviceId, "a stop never moves the session");
    }

    [Theory(
        DisplayName = "cast-behavior 14, cast-behavior 36: after a stop from the phone the TV plays on itself"
    )]
    [InlineData(Kind.Video)]
    [InlineData(Kind.Music)]
    public async Task Start_FromTheTvAfterAStopFromThePhone_PlaysOnTheTv(Kind kind)
    {
        (Actor phone, Actor tv) = await TwoDevicesAsync(kind);
        await StartAsync(kind, tv);
        await CommandAsync(phone, "stop");

        await StartAsync(kind, tv);

        View(kind).HasItem.Should().BeTrue();
        View(kind).Active.Should().Be(tv.DeviceId);
    }

    [Theory(DisplayName = "cast-behavior 38: a sender that leaves without stop changes nothing")]
    [InlineData(Kind.Video)]
    [InlineData(Kind.Music)]
    public async Task Disconnect_OfTheSenderWithoutStop_TheTvPlaysOn(Kind kind)
    {
        (Actor phone, Actor tv) = await TwoDevicesAsync(kind);
        await ChangeDeviceAsync(phone, tv);
        await StartAsync(kind, phone);
        await SeekAsync(phone, 120);

        await DisconnectAsync(phone);

        Playing(kind).Should().BeTrue();
        View(kind).HasItem.Should().BeTrue();
        await ShouldBeAtAsync(kind, tv.DeviceId, 120);
    }

    [Theory(DisplayName = "cast-behavior 39: a sender that comes back reads the running cast")]
    [InlineData(Kind.Video)]
    [InlineData(Kind.Music)]
    public async Task Reconnect_OfTheSender_ReadsTheRunningSession(Kind kind)
    {
        (Actor phone, Actor tv) = await TwoDevicesAsync(kind);
        await ChangeDeviceAsync(phone, tv);
        await StartAsync(kind, phone);
        await DisconnectAsync(phone);
        Actor returned = await ConnectAsync(kind, "phone");

        JsonElement state = await InvokeAsync(returned, "GetStateCommand");

        state.GetProperty("device_id").GetString().Should().Be(tv.DeviceId);
        state.GetProperty("is_playing").GetBoolean().Should().BeTrue();
        state.GetProperty("item").ValueKind.Should().Be(JsonValueKind.Object);
    }

    [Theory(DisplayName = "cast-behavior 29: a TV whose link ends is taken up at the same second")]
    [InlineData(Kind.Video)]
    [InlineData(Kind.Music)]
    public async Task Disconnect_OfTheTv_KeepsTheItemAndSecondForTheTvThatReturns(Kind kind)
    {
        (Actor phone, Actor tv) = await TwoDevicesAsync(kind);
        await StartAsync(kind, tv);
        await SeekAsync(tv, 120);
        await DisconnectAsync(tv);
        (await SettleAsync(() => !Playing(kind), TestDeadlines.SafetyNet))
            .Should()
            .BeTrue("the disconnected TV must stop playing before it reconnects");
        Actor returned = await ConnectAsync(kind, "tv");

        await ChangeDeviceAsync(phone, returned);

        View(kind).HasItem.Should().BeTrue();
        await ShouldBeAtAsync(kind, returned.DeviceId, 120);
    }

    public static TheoryData<Kind, string?, object?> BrokenCommands
    {
        get
        {
            TheoryData<Kind, string?, object?> cases = new();
            foreach (Kind kind in new[] { Kind.Video, Kind.Music })
            {
                cases.Add(kind, null, null);
                cases.Add(kind, "", null);
                cases.Add(kind, "a-command-of-a-newer-app", null);
                cases.Add(kind, "seek", "not-a-number");
                cases.Add(kind, "seek", int.MinValue);
                cases.Add(kind, "seek", int.MaxValue);
                cases.Add(kind, "volume", 101);
                cases.Add(kind, "seek", new string('9', 4096));
            }

            return cases;
        }
    }

    [Theory(
        DisplayName = "cast-behavior 32: a broken or unknown command is refused and harms nothing"
    )]
    [MemberData(nameof(BrokenCommands))]
    public async Task Command_BrokenOrUnknown_IsRefusedAndTheSessionStays(
        Kind kind,
        string? command,
        object? data
    )
    {
        (Actor phone, Actor tv) = await TwoDevicesAsync(kind);
        await StartAsync(kind, tv);
        await SeekAsync(tv, 60);

        JsonElement result = await CommandAsync(phone, command, data);

        result.GetProperty("ok").GetBoolean().Should().BeFalse($"{command} {data}: {result}");
        Playing(kind).Should().BeTrue();
        await ShouldBeAtAsync(kind, tv.DeviceId, 60);
    }

    [Theory(DisplayName = "cast-behavior 32: the same message twice has the effect of one")]
    [InlineData(Kind.Video)]
    [InlineData(Kind.Music)]
    public async Task Command_SentTwice_HasTheEffectOfOne(Kind kind)
    {
        (Actor phone, Actor tv) = await TwoDevicesAsync(kind);
        await StartAsync(kind, tv);

        await SeekAsync(phone, 70);
        await SeekAsync(phone, 70);
        await CommandAsync(phone, "pause");
        await CommandAsync(phone, "pause");

        Playing(kind).Should().BeFalse();
        await ShouldBeAtAsync(kind, tv.DeviceId, 70);
    }

    private async Task<List<int?>> SavedMovieTimesAsync()
    {
        IDbContextFactory<MediaContext> contextFactory = factory.Services.GetRequiredService<
            IDbContextFactory<MediaContext>
        >();
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        return await context
            .UserData.AsNoTracking()
            .Where(data => data.UserId == UserId && data.MovieId == MovieId)
            .Select(data => data.Time)
            .ToListAsync();
    }

    private async Task ForgetMovieProgressAsync()
    {
        IDbContextFactory<MediaContext> contextFactory = factory.Services.GetRequiredService<
            IDbContextFactory<MediaContext>
        >();
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        await context
            .UserData.Where(data => data.UserId == UserId && data.MovieId == MovieId)
            .ExecuteDeleteAsync();
    }

    [Fact(DisplayName = "cast-behavior 23: the TV's reports write one row for this user and item")]
    public async Task TimeReports_FromTheTv_WriteOneProgressRowWithTheLatestSecond()
    {
        await ForgetMovieProgressAsync();
        (Actor _, Actor tv) = await TwoDevicesAsync(Kind.Video);
        await StartAsync(Kind.Video, tv);

        await ReportTimeAsync(Kind.Video, tv, 300);
        await ReportTimeAsync(Kind.Video, tv, 300);
        await ReportTimeAsync(Kind.Video, tv, 400);

        (await SavedMovieTimesAsync()).Should().Equal(400);
    }

    [Fact(
        DisplayName = "cast-behavior 30: after a server restart the receiver still saves its place"
    )]
    public async Task TimeReport_AfterTheSessionWasLost_SavesTheSecondAndInventsNoSession()
    {
        await ForgetMovieProgressAsync();
        (Actor phone, Actor tv) = await TwoDevicesAsync(Kind.Video);
        await StartAsync(Kind.Video, tv);
        ClearSessions();

        await ReportTimeAsync(Kind.Video, tv, 250);
        JsonElement pause = await CommandAsync(phone, "pause");
        JsonElement state = await InvokeAsync(phone, "GetStateCommand");

        (await SavedMovieTimesAsync()).Should().Equal(250);
        pause.GetProperty("ok").GetBoolean().Should().BeTrue();
        state.ValueKind.Should().Be(JsonValueKind.Null);
        View(Kind.Video).Should().Be(new SessionView(null, false, 0));
    }

    private int? Volume(Kind kind) =>
        kind == Kind.Video
            ? factory
                .Services.GetRequiredService<VideoPlayerStateManager>()
                .GetState(UserId)
                ?.VolumePercentage
            : factory
                .Services.GetRequiredService<MusicPlayerStateManager>()
                .GetState(UserId)
                ?.VolumePercentage;

    [Theory(
        DisplayName = "cast-behavior 12, cast-behavior 13: a cast takes over at the same second"
    )]
    [InlineData(Kind.Video, false)]
    [InlineData(Kind.Video, true)]
    [InlineData(Kind.Music, false)]
    [InlineData(Kind.Music, true)]
    public async Task ChangeDevice_FromThePlayingPhone_MovesSecondAndPlayState(
        Kind kind,
        bool paused
    )
    {
        (Actor phone, Actor tv) = await TwoDevicesAsync(kind);
        await StartAsync(kind, phone);
        await SeekAsync(phone, 75);
        if (paused)
            await CommandAsync(phone, "pause");

        await ChangeDeviceAsync(phone, tv);

        await ShouldBeAtAsync(kind, tv.DeviceId, 75);
        Playing(kind).Should().Be(!paused);
    }

    [Fact(DisplayName = "cast-behavior 25: music hands over from one TV to the other")]
    public async Task ChangeDevice_FromTvToTv_LeavesOneActiveDeviceAtTheSameSecond()
    {
        (Actor phone, Actor tv) = await TwoDevicesAsync(Kind.Music);
        Actor otherTv = await ConnectAsync(Kind.Music, "other-tv");
        await StartAsync(Kind.Music, tv);
        await SeekAsync(phone, 45);

        await ChangeDeviceAsync(phone, otherTv);

        await ShouldBeAtAsync(Kind.Music, otherTv.DeviceId, 45);
        MusicRegistryDevice().Should().Be(otherTv.DeviceId);
        Playing(Kind.Music).Should().BeTrue();
    }

    [Theory(DisplayName = "cast-behavior 18: volume from either side, the last one counts")]
    [InlineData(Kind.Video)]
    [InlineData(Kind.Music)]
    public async Task Volume_FromSenderAndTv_EndsOnTheLastValue(Kind kind)
    {
        (Actor phone, Actor tv) = await TwoDevicesAsync(kind);
        await StartAsync(kind, tv);

        await SetVolumeAsync(kind, phone, 40);
        Volume(kind).Should().Be(40);
        await SetVolumeAsync(kind, tv, 70);
        await SetVolumeAsync(kind, phone, 25);

        Volume(kind).Should().Be(25);
        View(kind).Active.Should().Be(tv.DeviceId);
    }

    // The released apps send music volume and video volume through different hub methods.
    private static Task<JsonElement> SetVolumeAsync(Kind kind, Actor caller, int volume) =>
        kind == Kind.Video
            ? CommandAsync(caller, "volume", volume)
            : InvokeAsync(caller, "ChangeVolumeCommand", volume);

    [Theory(
        DisplayName = "cast-behavior 35: a sender clock that runs ahead does not move the place"
    )]
    [InlineData(10)]
    [InlineData(1440)]
    public async Task ReportPositionAt_FromAClockThatRunsAhead_IsStampedByTheServerClock(
        int minutesAhead
    )
    {
        (Actor _, Actor tv) = await TwoDevicesAsync(Kind.Music);
        await StartAsync(Kind.Music, tv);
        long ahead = DateTimeOffset.UtcNow.AddMinutes(minutesAhead).ToUnixTimeMilliseconds();

        MusicPlayerState? state = factory
            .Services.GetRequiredService<MusicPlayerStateManager>()
            .GetState(UserId);
        // A start drops reports for one second; end that window instead of waiting it out.
        if (state is not null)
            state.IgnoreCurrentTimeUntil = DateTime.MinValue;

        await InvokeAsync(tv, "ReportPositionAtCommand", 30_000, ahead);

        (state?.PositionCapturedAtMs ?? long.MaxValue)
            .Should()
            .BeLessThanOrEqualTo(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        await ShouldBeAtAsync(Kind.Music, tv.DeviceId, 30);
    }
}
