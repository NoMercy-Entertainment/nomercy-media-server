// ----------------------------------------------------------------------------
//  NoMercy Entertainment — Secure Local Media Server
//  Copyright (c) NoMercy Entertainment. All rights reserved.
//  SPDX-License-Identifier: GPL-3.0-or-later
// ----------------------------------------------------------------------------

using System.Text.Json;
using FluentAssertions;
using NoMercy.Tests.Api.Infrastructure;
using Xunit;

namespace NoMercy.Tests.Api;

public partial class CastSessionModelTests
{
    private bool Muted(Kind kind) =>
        kind == Kind.Video ? VideoSession().Muted : MusicSession().Muted;

    [Theory(
        DisplayName = "cast-behavior 3: a new start while the TV plays replaces the item there"
    )]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Start_OfAnotherTrackWhileTheTvPlays_PlaysItOnTheTv(bool fromTheTv)
    {
        (Actor phone, Actor tv) = await TwoDevicesAsync(Kind.Music);
        await StartAsync(Kind.Music, tv);

        await InvokeAsync(
            fromTheTv ? tv : phone,
            "StartPlaybackCommand",
            "album",
            NoMercyApiFactory.AlbumId1,
            NoMercyApiFactory.TrackId2
        );

        MusicSession().CurrentItem!.Id.Should().Be(NoMercyApiFactory.TrackId2);
        View(Kind.Music).Active.Should().Be(tv.DeviceId);
    }

    [Theory(DisplayName = "cast-behavior 13: a cast at the end of the item keeps that place")]
    [InlineData(Kind.Video)]
    [InlineData(Kind.Music)]
    public async Task ChangeDevice_WhilePausedAtTheEnd_KeepsTheEndOnTheTv(Kind kind)
    {
        (Actor phone, Actor tv) = await TwoDevicesAsync(kind);
        await StartAsync(kind, phone);
        SetItemLength(kind);
        await CommandAsync(phone, "pause");
        await SeekAsync(phone, 600);

        await ChangeDeviceAsync(phone, tv);

        View(kind).Active.Should().Be(tv.DeviceId);
        View(kind).HasItem.Should().BeTrue();
        View(kind).TimeMs.Should().Be(600_000);
    }

    [Theory(DisplayName = "cast-behavior 13: a cast before the first frame starts at the start")]
    [InlineData(Kind.Video)]
    [InlineData(Kind.Music)]
    public async Task ChangeDevice_RightAfterTheStart_PlaysFromTheStartOnTheTv(Kind kind)
    {
        await ForgetMovieProgressAsync();
        (Actor phone, Actor tv) = await TwoDevicesAsync(kind);
        await StartAsync(kind, phone);

        await ChangeDeviceAsync(phone, tv);

        Playing(kind).Should().BeTrue();
        View(kind).Active.Should().Be(tv.DeviceId);
        View(kind).TimeMs.Should().BeInRange(0, PlayingClockAllowanceMs);
    }

    [Theory(DisplayName = "cast-behavior 18: mute from either side is one switch for the session")]
    [InlineData(Kind.Video)]
    [InlineData(Kind.Music)]
    public async Task Mute_FromThePhoneThenTheTv_EndsOnSound(Kind kind)
    {
        (Actor phone, Actor tv) = await TwoDevicesAsync(kind);
        await StartAsync(kind, tv);

        await CommandAsync(phone, "mute");
        bool afterPhone = Muted(kind);
        await CommandAsync(tv, "mute");

        afterPhone.Should().BeTrue();
        Muted(kind).Should().BeFalse();
        View(kind).Active.Should().Be(tv.DeviceId);
    }

    [Theory(DisplayName = "cast-behavior 20: the end of the queue follows the repeat setting")]
    [InlineData("off", false)]
    [InlineData("one", true)]
    [InlineData("all", true)]
    public async Task Next_OnTheLastTrack_FollowsRepeat(string repeat, bool keepsPlaying)
    {
        (Actor phone, Actor tv) = await TwoDevicesAsync(Kind.Music);
        await StartAsync(Kind.Music, tv);
        MusicSession().Playlist.Clear();
        MusicSession().Backlog.Clear();
        MusicSession().Repeat = repeat;

        await CommandAsync(phone, "next");

        View(Kind.Music).HasItem.Should().Be(keepsPlaying);
        Playing(Kind.Music).Should().Be(keepsPlaying);
        if (keepsPlaying)
            View(Kind.Music).Active.Should().Be(tv.DeviceId);
    }

    [Fact(DisplayName = "cast-behavior 25: shuffle and repeat go with the music from TV to TV")]
    public async Task ChangeDevice_FromTvToTv_KeepsShuffleAndRepeat()
    {
        (Actor phone, Actor tv) = await TwoDevicesAsync(Kind.Music);
        Actor second = await ConnectAsync(Kind.Music, "second-tv");
        await StartAsync(Kind.Music, tv);
        await CommandAsync(phone, "shuffle");
        await CommandAsync(phone, "repeat");

        await ChangeDeviceAsync(phone, second);

        MusicSession().Shuffle.Should().BeTrue();
        MusicSession().Repeat.Should().Be("one");
        View(Kind.Music).Active.Should().Be(second.DeviceId);
    }

    [Theory(
        DisplayName = "cast-behavior 26: a TV that was killed reads its session when it is back"
    )]
    [InlineData(Kind.Video)]
    [InlineData(Kind.Music)]
    public async Task Reconnect_OfAKilledTv_ReadsTheItemAndTheSecond(Kind kind)
    {
        (Actor phone, Actor tv) = await TwoDevicesAsync(kind);
        await ChangeDeviceAsync(phone, tv);
        await StartAsync(kind, phone);
        await SeekAsync(phone, 200);
        await DisconnectAsync(tv);
        Actor returned = await ConnectAsync(kind, "tv");

        JsonElement state = await InvokeAsync(returned, "GetStateCommand");

        state.GetProperty("item").ValueKind.Should().Be(JsonValueKind.Object);
        state
            .GetProperty("progress_ms")
            .GetInt32()
            .Should()
            .BeInRange(200_000, 200_000 + PlayingClockAllowanceMs);
    }

    [Theory(
        DisplayName = "cast-behavior 32: pause or play sent twice changes nothing the second time"
    )]
    [InlineData(Kind.Video, "pause", false)]
    [InlineData(Kind.Music, "pause", false)]
    [InlineData(Kind.Video, "play", true)]
    [InlineData(Kind.Music, "play", true)]
    public async Task Command_SentTwice_HasTheEffectOfOnce(Kind kind, string command, bool playing)
    {
        (Actor phone, Actor tv) = await TwoDevicesAsync(kind);
        await StartAsync(kind, tv);

        await CommandAsync(phone, command);
        await CommandAsync(phone, command);

        Playing(kind).Should().Be(playing);
        View(kind).Active.Should().Be(tv.DeviceId);
    }
}
