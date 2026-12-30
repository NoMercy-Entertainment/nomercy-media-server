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
using Microsoft.Extensions.DependencyInjection;
using Moq;
using NoMercy.Api.Services.Music;
using NoMercy.Api.Services.Video;
using NoMercy.Api.WebSockets;
using NoMercy.Database.Models.Users;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;

namespace NoMercy.Tests.Api;

// What happens while the server waits for a TV app that may never show up.
public partial class CastSessionModelTests
{
    // Longer than the window the test server gives a TV app to show up.
    private static readonly TimeSpan PastTheWait = TimeSpan.FromSeconds(5);

    private const int NewVolume = 37;

    private async Task<(Actor Phone, Actor Tv, Task<JsonElement> Failure)> WaitingForTheTvAsync(
        Kind kind
    )
    {
        TheLaunchFails();
        (Actor phone, Actor tv) = await PlayingPhoneAndSeededTvAsync(kind);
        Task<JsonElement> failure = NextLaunchFailure(phone);
        await ChangeDeviceAsync(phone, tv);
        (await SettleAsync(() => LaunchesAsked() > 0, TestDeadlines.SafetyNet)).Should().BeTrue();
        return (phone, tv, failure);
    }

    private static async Task ShouldHearNothingAsync(Task<JsonElement> failure)
    {
        await SettleAsync(() => failure.IsCompleted, PastTheWait);
        failure.IsCompletedSuccessfully.Should().BeFalse("the older hand-off no longer counts");
    }

    private Guid? CurrentTrack() =>
        factory
            .Services.GetRequiredService<MusicPlayerStateManager>()
            .GetState(UserId)
            ?.CurrentItem?.Id;

    [Theory(DisplayName = "cast-behavior 4: a pause during the wait stays after the go-back")]
    [InlineData(Kind.Video)]
    [InlineData(Kind.Music)]
    public async Task ChangeDevice_PausedWhileWaiting_ComesBackPaused(Kind kind)
    {
        (Actor phone, Actor _, Task<JsonElement> failure) = await WaitingForTheTvAsync(kind);

        await CommandAsync(phone, "pause");

        await failure;
        Playing(kind).Should().BeFalse();
        await ShouldBeAtAsync(kind, phone.DeviceId, 60);
    }

    [Theory(DisplayName = "cast-behavior 4: a seek during the wait stays after the go-back")]
    [InlineData(Kind.Video)]
    [InlineData(Kind.Music)]
    public async Task ChangeDevice_SeekedWhileWaiting_ComesBackAtTheNewPosition(Kind kind)
    {
        (Actor phone, Actor _, Task<JsonElement> failure) = await WaitingForTheTvAsync(kind);

        await SeekAsync(phone, 90);

        await failure;
        await ShouldBeAtAsync(kind, phone.DeviceId, 90);
    }

    [Theory(DisplayName = "cast-behavior 4: a volume set during the wait stays after the go-back")]
    [InlineData(Kind.Video)]
    [InlineData(Kind.Music)]
    public async Task ChangeDevice_VolumeChangedWhileWaiting_KeepsTheNewVolume(Kind kind)
    {
        (Actor phone, Actor _, Task<JsonElement> failure) = await WaitingForTheTvAsync(kind);

        JsonElement set = await SetVolumeAsync(kind, phone, NewVolume);
        set.GetProperty("ok").GetBoolean().Should().BeTrue($"{set}");

        await failure;
        View(kind).Active.Should().Be(phone.DeviceId);
        Volume(kind).Should().Be(NewVolume);
    }

    [Fact(DisplayName = "cast-behavior 4: a skip during the wait keeps the new track")]
    public async Task ChangeDevice_NextTrackWhileWaiting_ComesBackOnThatTrack()
    {
        (Actor phone, Actor _, Task<JsonElement> failure) = await WaitingForTheTvAsync(Kind.Music);

        await CommandAsync(phone, "next");

        await failure;
        CurrentTrack().Should().Be(NoMercyApiFactory.TrackId2);
        View(Kind.Music).Active.Should().Be(phone.DeviceId);
        View(Kind.Music).TimeMs.Should().BeLessThan(20_000, "the old position is not put back");
    }

    [Fact(DisplayName = "cast-behavior 4: a skip forward during the wait stays after the go-back")]
    public async Task ChangeDevice_SkippedForwardWhileWaiting_ComesBackAtTheNewPosition()
    {
        (Actor phone, Actor _, Task<JsonElement> failure) = await WaitingForTheTvAsync(Kind.Video);
        await CommandAsync(phone, "forward", 30);
        int skippedTo = View(Kind.Video).TimeMs;
        skippedTo.Should().BeGreaterThan(60_000);

        await failure;

        View(Kind.Video).TimeMs.Should().Be(skippedTo);
        View(Kind.Video).Active.Should().Be(phone.DeviceId);
    }

    [Theory(DisplayName = "cast-behavior 4: picking the TV again voids the older wait")]
    [InlineData(Kind.Video)]
    [InlineData(Kind.Music)]
    public async Task ChangeDevice_SameTvAgainWhileWaiting_OnlyTheNewerHandOffCounts(Kind kind)
    {
        (Actor phone, Actor tv, Task<JsonElement> failure) = await WaitingForTheTvAsync(kind);
        TheLaunchWorks();

        await ChangeDeviceAsync(phone, tv);

        await ShouldHearNothingAsync(failure);
        View(kind).Active.Should().Be(tv.DeviceId);
    }

    [Theory(
        DisplayName = "cast-behavior 4: a repeat pick of a TV that is still starting goes back when it never shows"
    )]
    [InlineData(Kind.Video)]
    [InlineData(Kind.Music)]
    public async Task ChangeDevice_RepeatedOnAStartingTvThatNeverShows_ReturnsTheSession(Kind kind)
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
        Actor phone = await ConnectAsync(kind, "phone");
        (Device row, Actor tv) = await SeedTvAsync();
        // A TV that had the app is the one a repeat launch is held back for.
        factory.Services.GetRequiredService<DeviceBusRegistry>().NoteAppSeen(row.Id);
        await StartAsync(kind, phone);
        await SeekAsync(phone, 60);
        Task<JsonElement> failure = NextLaunchFailure(phone);
        await ChangeDeviceAsync(phone, tv);
        (await SettleAsync(() => LaunchesAsked() > 0, TestDeadlines.SafetyNet)).Should().BeTrue();

        await ChangeDeviceAsync(phone, tv);
        launch.SetException(new InvalidOperationException("the TV did not answer"));

        await failure;
        await ShouldBeAtAsync(kind, phone.DeviceId, 60);
    }

    [Theory(DisplayName = "cast-behavior 4: picking another device voids the older wait")]
    [InlineData(Kind.Video)]
    [InlineData(Kind.Music)]
    public async Task ChangeDevice_AnotherDeviceWhileWaiting_StaysThereWithoutANotice(Kind kind)
    {
        (Actor phone, Actor _, Task<JsonElement> failure) = await WaitingForTheTvAsync(kind);
        Actor laptop = await ConnectAsync(kind, "laptop");

        await ChangeDeviceAsync(phone, laptop);

        await ShouldHearNothingAsync(failure);
        View(kind).Active.Should().Be(laptop.DeviceId);
    }

    [Theory(
        DisplayName = "cast-behavior 4: a second dead TV gives the session back to the last device that had it"
    )]
    [InlineData(Kind.Video)]
    [InlineData(Kind.Music)]
    public async Task ChangeDevice_ASecondDeadTvWhileWaiting_ReturnsToThePhone(Kind kind)
    {
        (Actor phone, Actor _, Task<JsonElement> failure) = await WaitingForTheTvAsync(kind);
        (Device _, Actor other) = await SeedTvAsync();

        await ChangeDeviceAsync(phone, other);

        (await failure).GetProperty("device_id").GetString().Should().Be(other.DeviceId);
        await ShouldBeAtAsync(kind, phone.DeviceId, 60);
        Playing(kind).Should().BeTrue();
    }

    [Theory(DisplayName = "cast-behavior 4: a stop during the wait voids it")]
    [InlineData(Kind.Video)]
    [InlineData(Kind.Music)]
    public async Task Stop_WhileWaiting_NothingComesBack(Kind kind)
    {
        (Actor phone, Actor _, Task<JsonElement> failure) = await WaitingForTheTvAsync(kind);

        await CommandAsync(phone, "stop");

        await ShouldHearNothingAsync(failure);
        View(kind).HasItem.Should().BeFalse();
        View(kind).Active.Should().NotBe(phone.DeviceId);
    }

    [Theory(DisplayName = "cast-behavior 4: a sender that left during the wait gets nothing back")]
    [InlineData(Kind.Video)]
    [InlineData(Kind.Music)]
    public async Task ChangeDevice_SenderLeavesWhileWaiting_NoDeviceHoldsTheSession(Kind kind)
    {
        TheLaunchFails();
        (Actor phone, Actor tv) = await PlayingPhoneAndSeededTvAsync(kind);
        Actor laptop = await ConnectAsync(kind, "laptop");
        Task<JsonElement> failure = NextLaunchFailure(laptop);
        await ChangeDeviceAsync(phone, tv);

        await DisconnectAsync(phone);

        await failure;
        View(kind).Active.Should().BeNull();
        View(kind).HasItem.Should().BeTrue();
        Playing(kind).Should().BeFalse();
    }

    [Theory(DisplayName = "cast-behavior 4: a TV another user took does not keep the session")]
    [InlineData(Kind.Video)]
    [InlineData(Kind.Music)]
    public async Task ChangeDevice_AnotherUserTakesTheTvWhileWaiting_ReturnsTheSession(Kind kind)
    {
        (Actor phone, Actor tv, Task<JsonElement> failure) = await WaitingForTheTvAsync(kind);

        await using HubConnection theirTv = await HubTestConnection.ConnectAsync(
            factory,
            $"{HubName(kind)}?client_id={tv.DeviceId}&client_type=tv&client_name={tv.Name}",
            TestAuthHandler.SecondaryUserId
        );

        await failure;
        await ShouldBeAtAsync(kind, phone.DeviceId, 60);
    }

    // Only music has a release: the video hub refuses an empty device id.
    [Fact(DisplayName = "cast-behavior 4: releasing the TV during the wait voids it")]
    public async Task ChangeDevice_ReleasedByTheTvWhileWaiting_NothingComesBack()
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
        (Actor phone, Actor tv) = await PlayingPhoneAndSeededTvAsync(Kind.Music);
        Task<JsonElement> failure = NextLaunchFailure(phone);
        await ChangeDeviceAsync(phone, tv);
        (await SettleAsync(() => LaunchesAsked() > 0, TestDeadlines.SafetyNet)).Should().BeTrue();

        Actor tvApp = await OpenTvAppAsync(Kind.Music, tv);
        await InvokeAsync(tvApp, "ChangeDeviceCommand", string.Empty);
        View(Kind.Music).Active.Should().BeNull("the TV let the session go");
        await DisconnectAsync(tvApp);
        launch.SetException(new InvalidOperationException("the TV did not answer"));

        await ShouldHearNothingAsync(failure);
        View(Kind.Music).Active.Should().BeNull();
    }
}
