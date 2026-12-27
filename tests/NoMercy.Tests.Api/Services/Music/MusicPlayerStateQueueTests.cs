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
using NoMercy.Api.DTOs.Music;
using NoMercy.Api.Services.Music;
using NoMercy.Database.Models.Music;
using NoMercy.Database.Models.Users;
using NoMercy.Networking.Messaging;
using Xunit;

namespace NoMercy.Tests.Api.Services.Music;

[Trait("Category", "Unit")]
public class MusicPlayerStateQueueTests
{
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

    [Fact]
    public void WrapBacklogIntoPlaylist_StartsTheFirstPlayedTrackAndQueuesTheRest()
    {
        PlaylistTrackDto first = Track("first");
        PlaylistTrackDto second = Track("second");
        MusicPlayerState state = new() { Backlog = [first, second], PlayState = false };
        state.SetPosition(90_000);

        state.WrapBacklogIntoPlaylist().Should().BeTrue();

        state.CurrentItem.Should().BeSameAs(first);
        state.Playlist.Should().Equal(second);
        state.Backlog.Should().BeEmpty();
        state.PlayState.Should().BeTrue();
        state.Time.Should().Be(0);
    }

    [Fact]
    public void WrapBacklogIntoPlaylist_NothingPlayed_Stops()
    {
        MusicPlayerState state = new() { CurrentItem = Track("current"), PlayState = true };

        state.WrapBacklogIntoPlaylist().Should().BeFalse();

        state.CurrentItem.Should().BeNull();
        state.PlayState.Should().BeFalse();
        state.Playlist.Should().BeEmpty();
    }

    [Fact]
    public void SkipTo_MovesTheCurrentAndSkippedTracksToTheBacklog()
    {
        PlaylistTrackDto current = Track("current");
        PlaylistTrackDto skipped = Track("skipped");
        PlaylistTrackDto target = Track("target");
        PlaylistTrackDto after = Track("after");
        MusicPlayerState state = new()
        {
            CurrentItem = current,
            Playlist = [skipped, target, after],
            PlayState = false,
        };

        state.SkipTo(1, target);

        state.CurrentItem.Should().BeSameAs(target);
        state.Backlog.Should().Equal(current, skipped);
        state.Playlist.Should().Equal(after);
        state.PlayState.Should().BeTrue();
        state.Time.Should().Be(0);
        state.IgnoreCurrentTimeUntil.Should().BeAfter(DateTime.UtcNow);
    }

    [Fact]
    public void GoBackTo_ContinuesWithTheTrackAfterThePickedOne()
    {
        PlaylistTrackDto first = Track("first");
        PlaylistTrackDto second = Track("second");
        PlaylistTrackDto third = Track("third");
        PlaylistTrackDto fourth = Track("fourth");
        // The list was started on its first track, which a new list also puts in the backlog.
        MusicPlayerState state = new()
        {
            CurrentItem = third,
            Backlog = [first, first, second],
            Playlist = [fourth],
            PlayState = false,
        };
        state.SetPosition(90_000);

        state.GoBackTo(first).Should().BeTrue();

        state.CurrentItem.Should().BeSameAs(first);
        state.Playlist.Should().Equal(second, third, fourth);
        state.Backlog.Should().Equal(first);
        state.PlayState.Should().BeTrue();
        state.Time.Should().Be(0);
    }

    [Fact]
    public void GoBackTo_ATrackThatWasNotPlayed_ChangesNothing()
    {
        PlaylistTrackDto current = Track("current");
        PlaylistTrackDto played = Track("played");
        MusicPlayerState state = new() { CurrentItem = current, Backlog = [played] };

        state.GoBackTo(Track("unknown")).Should().BeFalse();

        state.CurrentItem.Should().BeSameAs(current);
        state.Backlog.Should().Equal(played);
        state.Playlist.Should().BeEmpty();
    }

    private static List<PlaylistTrackDto> Tracks(int count) =>
        [.. Enumerable.Range(1, count).Select(number => Track($"track-{number}"))];

    private static void SendShuffle(MusicPlayerState state)
    {
        MusicPlaybackService service = new(
            new(),
            Mock.Of<IServiceProvider>(),
            Mock.Of<IClientMessenger>(),
            new()
        );
        User user = new() { Id = Guid.NewGuid(), Name = "listener" };
        state.Actions = new() { Disallows = new() };

        new MusicPlaybackCommandHandler(service).HandleCommand(user, "shuffle", null, state);
    }

    [Fact]
    public void Shuffle_On_MixesTheUpcomingTracksAndKeepsThePlayingTrackAndBacklog()
    {
        PlaylistTrackDto current = Track("current");
        PlaylistTrackDto played = Track("played");
        List<PlaylistTrackDto> upcoming = Tracks(50);
        MusicPlayerState state = new()
        {
            CurrentItem = current,
            Backlog = [played],
            Playlist = [.. upcoming],
        };
        List<PlaylistTrackDto> before = state.Playlist;

        SendShuffle(state);

        state.Shuffle.Should().BeTrue();
        state.Playlist.Should().BeEquivalentTo(upcoming);
        state.Playlist.Should().NotEqual(upcoming);
        state.Playlist.Should().NotBeSameAs(before);
        before.Should().Equal(upcoming);
        state.CurrentItem.Should().BeSameAs(current);
        state.Backlog.Should().Equal(played);
        state.QueueVersion.Should().Be(1);
    }

    [Fact]
    public void Shuffle_Off_ReturnsTheListOrderStartingAfterThePlayingTrack()
    {
        List<PlaylistTrackDto> list = Tracks(50);
        MusicPlayerState state = new() { CurrentItem = list[0], Playlist = [.. list.Skip(1)] };
        SendShuffle(state);
        state.Playlist.Should().NotEqual(list.Skip(1));
        PlaylistTrackDto playing = state.Playlist[2];
        state.SkipTo(2, playing);
        List<PlaylistTrackDto> remaining = [.. state.Playlist];
        int playingPlace = list.IndexOf(playing);

        SendShuffle(state);

        state.Shuffle.Should().BeFalse();
        state
            .Playlist.Should()
            .Equal(
                list.Skip(playingPlace + 1)
                    .Concat(list.Take(playingPlace))
                    .Where(remaining.Contains)
            );
        state.QueueVersion.Should().Be(2);
    }

    [Fact]
    public void Shuffle_Off_EntriesThatJoinedKeepTheirOrderAtTheEnd()
    {
        List<PlaylistTrackDto> list = Tracks(50);
        PlaylistTrackDto firstJoined = Track("first-joined");
        PlaylistTrackDto secondJoined = Track("second-joined");
        MusicPlayerState state = new() { CurrentItem = list[0], Playlist = [.. list.Skip(1)] };
        SendShuffle(state);
        state.Playlist.Should().NotEqual(list.Skip(1));
        state.Playlist = [firstJoined, .. state.Playlist, secondJoined];

        SendShuffle(state);

        state.Playlist.Should().Equal([.. list.Skip(1), firstJoined, secondJoined]);
    }

    [Fact]
    public void Shuffle_OnAndOff_ATrackQueuedTwiceIsNeitherLostNorDoubled()
    {
        List<PlaylistTrackDto> list = Tracks(50);
        List<PlaylistTrackDto> upcoming = [.. list.Skip(1), list[10] with { }, list[20], list[0]];
        MusicPlayerState state = new() { CurrentItem = list[0], Playlist = [.. upcoming] };

        SendShuffle(state);
        List<Guid> mixed = [.. state.Playlist.Select(track => track.Id)];
        SendShuffle(state);

        mixed.Should().BeEquivalentTo(upcoming.Select(track => track.Id));
        mixed.Should().NotEqual(upcoming.Select(track => track.Id));
        state.Playlist.Select(track => track.Id).Should().Equal(upcoming.Select(track => track.Id));
    }

    [Fact]
    public void Shuffle_OnAndOff_TheAnnouncedNextTrackStaysFirst()
    {
        List<PlaylistTrackDto> list = Tracks(50);
        MusicPlayerState state = new()
        {
            CurrentItem = list[0],
            Playlist = [.. list.Skip(1)],
            CrossfadeSignalSent = true,
        };

        SendShuffle(state);

        state.Playlist[0].Should().BeSameAs(list[1]);
        state.Playlist.Should().NotEqual(list.Skip(1));

        PlaylistTrackDto announced = list[30];
        state.Playlist = [announced, .. state.Playlist.Where(track => track.Id != announced.Id)];

        SendShuffle(state);

        state
            .Playlist.Should()
            .Equal([announced, .. list.Skip(1).Where(track => track.Id != announced.Id)]);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Shuffle_OnAndOff_AShortQueueKeepsItsTracksAndIsStillBroadcast(int upcomingCount)
    {
        List<PlaylistTrackDto> upcoming = Tracks(upcomingCount);
        MusicPlayerState state = new() { CurrentItem = Track("current"), Playlist = [.. upcoming] };

        SendShuffle(state);
        state.Playlist.Should().Equal(upcoming);
        SendShuffle(state);

        state.Playlist.Should().Equal(upcoming);
        state.QueueVersion.Should().Be(2);
    }

    [Fact]
    public void Shuffle_RepeatAll_AfterTheWrapTheTracksPlayInTheOrderTheyWerePlayed()
    {
        PlaylistTrackDto current = Track("current");
        List<PlaylistTrackDto> upcoming = Tracks(50);
        MusicPlayerState state = new()
        {
            CurrentItem = current,
            Playlist = [.. upcoming],
            Repeat = "all",
        };
        SendShuffle(state);
        List<PlaylistTrackDto> mixed = [.. state.Playlist];
        state.SkipTo(mixed.Count - 1, mixed[^1]);
        state.Backlog.Add(mixed[^1]);

        state.WrapBacklogIntoPlaylist();

        mixed.Should().NotEqual(upcoming);
        state.CurrentItem.Should().BeSameAs(current);
        state.Playlist.Should().Equal(mixed);
    }
}
