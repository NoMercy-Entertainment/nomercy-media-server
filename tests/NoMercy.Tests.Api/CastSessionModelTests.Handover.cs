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
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using NoMercy.Api.WebSockets;
using NoMercy.Database;
using NoMercy.Database.Models.Users;
using Xunit;

namespace NoMercy.Tests.Api;

public partial class CastSessionModelTests
{
    private const string ReceiverName = "Model TV";

    // The launcher remembers addresses, so every TV gets its own.
    private static int _lastTvAddress = 100;

    private async Task<(Device Row, Actor Tv)> SeedTvAsync(bool withAddress = true)
    {
        string deviceId = $"cast-model-launch-{Guid.NewGuid():N}";
        Device row = new()
        {
            Id = Ulid.NewUlid(),
            DeviceId = deviceId,
            Name = "Model Launch TV",
            Type = "tv",
            // A private address: the server never launches at one outside its own network.
            LanIp = withAddress ? $"10.20.30.{Interlocked.Increment(ref _lastTvAddress)}" : null,
            Fingerprint = $"fp-{Guid.NewGuid()}",
            OwnerUserId = UserId,
        };
        IDbContextFactory<MediaContext> contextFactory = factory.Services.GetRequiredService<
            IDbContextFactory<MediaContext>
        >();
        await using MediaContext context = await contextFactory.CreateDbContextAsync();
        context.Devices.Add(row);
        await context.SaveChangesAsync();
        return (row, new("sleeping-tv", deviceId));
    }

    private void TheLaunchFails()
    {
        factory.ChromeCast.Reset();
        factory
            .ChromeCast.Setup(cast => cast.FindReceiverNameByIpAsync(It.IsAny<string>()))
            .ReturnsAsync(ReceiverName);
        factory
            .ChromeCast.Setup(cast =>
                cast.LaunchAndroidReceiver(
                    It.IsAny<string?>(),
                    It.IsAny<object?>(),
                    It.IsAny<bool>()
                )
            )
            .ThrowsAsync(new InvalidOperationException("the TV did not answer"));
    }

    private void TheLaunchWorks() =>
        factory
            .ChromeCast.Setup(cast =>
                cast.LaunchAndroidReceiver(
                    It.IsAny<string?>(),
                    It.IsAny<object?>(),
                    It.IsAny<bool>()
                )
            )
            .Returns(Task.CompletedTask);

    private int LaunchesAsked() =>
        factory.ChromeCast.Invocations.Count(call => call.Method.Name == "LaunchAndroidReceiver");

    private static Task<JsonElement> NextLaunchFailure(Actor listener)
    {
        TaskCompletionSource<JsonElement> heard = new(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        listener.Connection!.On<JsonElement>(
            "CastLaunchFailed",
            notice => heard.TrySetResult(notice)
        );
        return heard.Task.WaitAsync(TestDeadlines.SafetyNet);
    }

    [Theory(
        DisplayName = "cast-behavior 4: a failed launch gives the session back where it was, playing or paused"
    )]
    [InlineData(Kind.Video, true)]
    [InlineData(Kind.Video, false)]
    [InlineData(Kind.Music, true)]
    [InlineData(Kind.Music, false)]
    public async Task ChangeDevice_ToATvThatCannotBeLaunched_ReturnsTheSession(
        Kind kind,
        bool playing
    )
    {
        TheLaunchFails();
        Actor phone = await ConnectAsync(kind, "phone");
        (Device _, Actor tv) = await SeedTvAsync();
        await StartAsync(kind, phone);
        await SeekAsync(phone, 60);
        if (!playing)
            await CommandAsync(phone, "pause");
        Task<JsonElement> failure = NextLaunchFailure(phone);

        await ChangeDeviceAsync(phone, tv);

        JsonElement notice = await failure;
        notice.GetProperty("device_id").GetString().Should().Be(tv.DeviceId);
        notice.GetProperty("error_code").GetString().Should().Be("cast_start_failed");
        await ShouldBeAtAsync(kind, phone.DeviceId, 60);
        Playing(kind).Should().Be(playing);
    }

    [Theory(DisplayName = "cast-behavior 4: a TV without an address does not keep the session")]
    [InlineData(Kind.Video)]
    [InlineData(Kind.Music)]
    public async Task ChangeDevice_ToATvWithoutAnAddress_ReturnsTheSession(Kind kind)
    {
        TheLaunchFails();
        Actor phone = await ConnectAsync(kind, "phone");
        (Device _, Actor tv) = await SeedTvAsync(withAddress: false);
        await StartAsync(kind, phone);
        await SeekAsync(phone, 60);
        Task<JsonElement> failure = NextLaunchFailure(phone);

        await ChangeDeviceAsync(phone, tv);

        (await failure)
            .GetProperty("error_code")
            .GetString()
            .Should()
            .Be("cast_target_unreachable");
        await ShouldBeAtAsync(kind, phone.DeviceId, 60);
    }

    [Theory(
        DisplayName = "cast-behavior 4: a picked TV that cannot be launched is not kept picked"
    )]
    [InlineData(Kind.Video)]
    [InlineData(Kind.Music)]
    public async Task Claim_OfATvThatCannotBeLaunched_LeavesNoDevicePicked(Kind kind)
    {
        TheLaunchFails();
        Actor phone = await ConnectAsync(kind, "phone");
        (Device _, Actor tv) = await SeedTvAsync();
        Task<JsonElement> failure = NextLaunchFailure(phone);

        await ChangeDeviceAsync(phone, tv);

        await failure;
        View(kind).Active.Should().BeNull();
    }

    [Theory(DisplayName = "cast-behavior 4: a second try on the same TV works")]
    [InlineData(Kind.Video)]
    [InlineData(Kind.Music)]
    public async Task ChangeDevice_AgainAfterAFailedLaunch_LaunchesAndMoves(Kind kind)
    {
        TheLaunchFails();
        Actor phone = await ConnectAsync(kind, "phone");
        (Device row, Actor tv) = await SeedTvAsync();
        // A TV that had the app is the one a repeat launch is held back for.
        factory.Services.GetRequiredService<DeviceBusRegistry>().NoteAppSeen(row.Id);
        await StartAsync(kind, phone);
        Task<JsonElement> failure = NextLaunchFailure(phone);
        await ChangeDeviceAsync(phone, tv);
        await failure;
        int asked = LaunchesAsked();
        TheLaunchWorks();

        await ChangeDeviceAsync(phone, tv);

        (await SettleAsync(() => LaunchesAsked() > asked, TestDeadlines.SafetyNet))
            .Should()
            .BeTrue("the TV is asked again");
        View(kind).Active.Should().Be(tv.DeviceId);
    }

    private void NoReceiverAnswers()
    {
        TheLaunchFails();
        factory
            .ChromeCast.Setup(cast => cast.FindReceiverNameByIpAsync(It.IsAny<string>()))
            .ReturnsAsync((string?)null);
    }

    private async Task<(Actor Phone, Actor Tv)> PlayingPhoneAndSeededTvAsync(Kind kind)
    {
        Actor phone = await ConnectAsync(kind, "phone");
        (Device _, Actor tv) = await SeedTvAsync();
        _actors.Add(tv);
        await StartAsync(kind, phone);
        await SeekAsync(phone, 60);
        return (phone, tv);
    }

    // The connect must say "tv", or it rewrites the stored row and the TV is no longer one.
    private Task<Actor> OpenTvAppAsync(Kind kind, Actor tv) => ConnectAsync(kind, tv.Name, "tv");

    private async Task ShouldStayOnTheTvAsync(Kind kind, Actor tv, Task<JsonElement> failure)
    {
        // Longer than the window the test server gives a TV app to show up.
        await SettleAsync(() => failure.IsCompleted, TimeSpan.FromSeconds(5));
        failure.IsCompletedSuccessfully.Should().BeFalse("the hand-off worked");
        View(kind).Active.Should().Be(tv.DeviceId);
    }

    [Theory(DisplayName = "cast-behavior 4: a connected TV needs no Cast receiver")]
    [InlineData(Kind.Video)]
    [InlineData(Kind.Music)]
    public async Task ChangeDevice_ToAConnectedTvWithNoCastReceiver_HandsOffWithoutALaunch(
        Kind kind
    )
    {
        NoReceiverAnswers();
        (Actor phone, Actor tv) = await PlayingPhoneAndSeededTvAsync(kind);
        await OpenTvAppAsync(kind, tv);
        Task<JsonElement> failure = NextLaunchFailure(phone);

        await ChangeDeviceAsync(phone, tv);

        await ShouldStayOnTheTvAsync(kind, tv, failure);
        LaunchesAsked().Should().Be(0);
    }

    [Theory(
        DisplayName = "cast-behavior 4: a TV app that connects while a launch runs keeps the session"
    )]
    [InlineData(Kind.Video)]
    [InlineData(Kind.Music)]
    public async Task ChangeDevice_WhenTheAppConnectsWhileAFailingLaunchRuns_StaysOnTheTv(Kind kind)
    {
        TheLaunchFails();
        TaskCompletionSource launch = new(TaskCreationOptions.RunContinuationsAsynchronously);
        factory
            .ChromeCast.Setup(cast =>
                cast.LaunchAndroidReceiver(
                    It.IsAny<string?>(),
                    It.IsAny<object?>(),
                    It.IsAny<bool>()
                )
            )
            .Returns(launch.Task);
        (Actor phone, Actor tv) = await PlayingPhoneAndSeededTvAsync(kind);
        Task<JsonElement> failure = NextLaunchFailure(phone);
        await ChangeDeviceAsync(phone, tv);
        (await SettleAsync(() => LaunchesAsked() > 0, TestDeadlines.SafetyNet)).Should().BeTrue();

        await OpenTvAppAsync(kind, tv);
        launch.SetException(new InvalidOperationException("the TV did not answer"));

        await ShouldStayOnTheTvAsync(kind, tv, failure);
    }

    [Theory(DisplayName = "cast-behavior 4: a TV nothing can reach gives the playing session back")]
    [InlineData(Kind.Video)]
    [InlineData(Kind.Music)]
    public async Task ChangeDevice_ToATvWithNoAppAndNoReceiver_ReturnsThePlayingSession(Kind kind)
    {
        NoReceiverAnswers();
        (Actor phone, Actor tv) = await PlayingPhoneAndSeededTvAsync(kind);
        Task<JsonElement> failure = NextLaunchFailure(phone);

        await ChangeDeviceAsync(phone, tv);

        (await failure)
            .GetProperty("error_code")
            .GetString()
            .Should()
            .Be("cast_target_unreachable");
        await ShouldBeAtAsync(kind, phone.DeviceId, 60);
        Playing(kind).Should().BeTrue();
    }

    [Theory(DisplayName = "cast-behavior 4: a TV app that starts slowly keeps the session")]
    [InlineData(Kind.Video)]
    [InlineData(Kind.Music)]
    public async Task ChangeDevice_WhenTheAppConnectsAfterTheLaunchFailed_StaysOnTheTv(Kind kind)
    {
        TheLaunchFails();
        (Actor phone, Actor tv) = await PlayingPhoneAndSeededTvAsync(kind);
        Task<JsonElement> failure = NextLaunchFailure(phone);
        await ChangeDeviceAsync(phone, tv);
        (await SettleAsync(() => LaunchesAsked() > 0, TestDeadlines.SafetyNet)).Should().BeTrue();

        await OpenTvAppAsync(kind, tv);

        await ShouldStayOnTheTvAsync(kind, tv, failure);
    }

    [Theory(DisplayName = "cast-behavior 32: a device id nobody has is refused and moves nothing")]
    [InlineData(Kind.Video)]
    [InlineData(Kind.Music)]
    public async Task ChangeDevice_ToAnUnknownDevice_AnswersNotFound(Kind kind)
    {
        (Actor phone, Actor tv) = await TwoDevicesAsync(kind);
        await StartAsync(kind, tv);
        await SeekAsync(tv, 60);

        JsonElement result = await InvokeAsync(
            phone,
            "ChangeDeviceCommand",
            $"cast-model-nobody-{Guid.NewGuid():N}"
        );

        result.GetProperty("ok").GetBoolean().Should().BeFalse($"{result}");
        result.GetProperty("error_code").GetString().Should().Be("not_found");
        await ShouldBeAtAsync(kind, tv.DeviceId, 60);
    }

    [Theory(DisplayName = "cast-behavior 35: a sender with a good clock gets its own capture time")]
    [InlineData(-1_500, -1_500)]
    [InlineData(-200, -200)]
    public async Task ReportPositionAt_WithinTheClockWindow_KeepsTheCaptureTime(
        int age,
        int expectedAge
    )
    {
        (Actor _, Actor tv) = await TwoDevicesAsync(Kind.Music);
        await StartAsync(Kind.Music, tv);
        MusicSession().IgnoreCurrentTimeUntil = DateTime.MinValue;
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        await InvokeAsync(tv, "ReportPositionAtCommand", 30_000, now + age);

        MusicSession().PositionCapturedAtMs.Should().Be(now + expectedAge);
        MusicSession().Time.Should().BeInRange(30_000, 30_000 + PlayingClockAllowanceMs);
    }

    [Fact(DisplayName = "cast-behavior 35: a video position lands on the second the TV reported")]
    public async Task SetTime_FromTheTv_MovesTheVideoToThatSecond()
    {
        (Actor _, Actor tv) = await TwoDevicesAsync(Kind.Video);
        await StartAsync(Kind.Video, tv);

        await ReportTimeAsync(Kind.Video, tv, 300);

        View(Kind.Video).TimeMs.Should().Be(300_000);
    }
}
