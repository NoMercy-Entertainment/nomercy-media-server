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
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Queries.Continue;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Database.Queries.Continue;

/// <summary>A show leaves the continue row when its last playable episode is finished, as on today's home.</summary>
[Trait("Category", "Unit")]
public sealed class ContinueQueriesEndedShowTests : IDisposable
{
    private const int ShowId = 2001;
    private const int FirstEpisode = 20010;
    private const int SecondEpisode = 20011;
    private const int EpisodeSeconds = 1000;
    private const int FinishedAt = 960;

    private readonly BudgetDatabase _database = new(movies: 0, shows: 1);

    public void Dispose() => _database.Dispose();

    private void Watchlist()
    {
        using MediaContext context = _database.CreateDbContext();
        context.WatchListItems.Add(new() { UserId = BudgetDatabase.Caller, TvId = ShowId });
        context.SaveChanges();
    }

    private Ulid PlaceFile(int episodeId, int? lastEpisodeNumber = null)
    {
        using MediaContext context = _database.CreateDbContext();
        Ulid id = Ulid.NewUlid();
        VideoFile file = new()
        {
            Id = id,
            EpisodeId = episodeId,
            LastEpisodeNumber = lastEpisodeNumber,
            Folder = "/s",
            HostFolder = "/s",
            Filename = $"placed-{episodeId}-{id}.mkv",
            Languages = "en",
            Quality = "1080p",
            Share = "s",
            Duration = TimeSpan.FromSeconds(EpisodeSeconds).ToString(),
        };
        context.VideoFiles.Add(file);
        context.SaveChanges();
        return file.Id;
    }

    private void Play(Ulid file, int seconds, int day, bool removed = false)
    {
        using MediaContext context = _database.CreateDbContext();
        context.UserData.Add(
            new()
            {
                UserId = BudgetDatabase.Caller,
                TvId = ShowId,
                VideoFileId = file,
                Type = "tv",
                Time = seconds,
                RemovedFromContinueWatching = removed,
                LastPlayedDate = $"2026-12-{day:D2}T10:00:00.0000000Z",
            }
        );
        context.SaveChanges();
    }

    private Task<List<ContinueRow>> Rows() =>
        new ContinueQueries(_database.Viewing()).ForViewer(default);

    [Fact]
    public async Task A_show_whose_last_episode_is_finished_leaves_the_row()
    {
        Play(PlaceFile(SecondEpisode), FinishedAt, day: 1);

        (await Rows()).Should().BeEmpty();
    }

    [Fact]
    public async Task A_listed_later_episode_without_a_file_keeps_the_show()
    {
        Play(PlaceFile(FirstEpisode), FinishedAt, day: 1);

        (await Rows()).Should().ContainSingle().Which.StartsOn.Should().BeNull();
    }

    [Fact]
    public async Task A_finished_older_file_of_the_last_episode_keeps_the_show()
    {
        Ulid older = PlaceFile(SecondEpisode);
        await Task.Delay(2);
        PlaceFile(SecondEpisode);
        Play(older, FinishedAt, day: 1);

        (await Rows()).Should().ContainSingle();
    }

    [Fact]
    public async Task A_finished_file_that_runs_into_the_last_episode_keeps_the_show()
    {
        Play(PlaceFile(FirstEpisode, lastEpisodeNumber: 2), FinishedAt, day: 1);

        (await Rows()).Should().ContainSingle();
    }

    [Fact]
    public async Task A_listed_title_never_played_gets_a_card()
    {
        Watchlist();

        (await Rows()).Should().ContainSingle().Which.TitleId.Should().Be(ShowId);
    }

    [Fact]
    public async Task A_listed_title_with_a_hidden_play_gets_no_fresh_card()
    {
        Watchlist();
        Play(PlaceFile(FirstEpisode), EpisodeSeconds / 2, day: 1, removed: true);

        (await Rows()).Should().BeEmpty();
    }

    [Fact]
    public async Task A_listed_title_that_was_played_shows_once()
    {
        Watchlist();
        Play(PlaceFile(FirstEpisode), EpisodeSeconds / 2, day: 1);

        (await Rows()).Should().ContainSingle();
    }

    [Fact]
    public async Task A_show_whose_last_episode_is_half_way_stays()
    {
        Play(PlaceFile(SecondEpisode), EpisodeSeconds / 2, day: 1);

        (await Rows()).Should().ContainSingle();
    }

    [Fact]
    public async Task A_finished_episode_with_a_later_playable_one_keeps_the_show()
    {
        PlaceFile(SecondEpisode);
        Play(PlaceFile(FirstEpisode), FinishedAt, day: 1);

        (await Rows()).Should().ContainSingle();
    }

    [Fact]
    public async Task An_older_half_watched_episode_does_not_bring_an_ended_show_back()
    {
        Play(PlaceFile(FirstEpisode), EpisodeSeconds / 2, day: 1);
        Play(PlaceFile(SecondEpisode), FinishedAt, day: 2);

        (await Rows()).Should().BeEmpty();
    }

    [Fact]
    public async Task Going_back_to_an_earlier_episode_brings_an_ended_show_back()
    {
        Play(PlaceFile(SecondEpisode), FinishedAt, day: 1);
        Play(PlaceFile(FirstEpisode), EpisodeSeconds / 2, day: 2);

        (await Rows()).Should().ContainSingle();
    }

    [Fact]
    public async Task A_half_watched_episode_is_the_one_the_card_starts_on()
    {
        PlaceFile(SecondEpisode);
        Play(PlaceFile(FirstEpisode), EpisodeSeconds / 2, day: 1);

        (await Rows()).Should().ContainSingle().Which.StartsOn.Should().Be(new EpisodeMark(1, 1));
    }

    [Fact]
    public async Task After_a_finished_episode_the_card_starts_on_the_next_one()
    {
        PlaceFile(SecondEpisode);
        Play(PlaceFile(FirstEpisode), FinishedAt, day: 1);

        (await Rows()).Should().ContainSingle().Which.StartsOn.Should().Be(new EpisodeMark(1, 2));
    }
}
