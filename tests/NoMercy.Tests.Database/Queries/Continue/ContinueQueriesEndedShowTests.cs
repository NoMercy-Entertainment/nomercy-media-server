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

    private Ulid PlaceFile(int episodeId)
    {
        using MediaContext context = _database.CreateDbContext();
        VideoFile file = new()
        {
            Id = Ulid.NewUlid(),
            EpisodeId = episodeId,
            Folder = "/s",
            HostFolder = "/s",
            Filename = $"placed-{episodeId}.mkv",
            Languages = "en",
            Quality = "1080p",
            Share = "s",
            Duration = TimeSpan.FromSeconds(EpisodeSeconds).ToString(),
        };
        context.VideoFiles.Add(file);
        context.SaveChanges();
        return file.Id;
    }

    private void Play(Ulid file, int seconds, int day)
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
                LastPlayedDate = $"2026-12-{day:D2}T10:00:00.0000000Z",
            }
        );
        context.SaveChanges();
    }

    private Task<List<ContinueRow>> Rows() =>
        new ContinueQueries(_database.Viewing()).ForViewer(default);

    [Fact]
    public async Task A_show_whose_last_playable_episode_is_finished_leaves_the_row()
    {
        Play(PlaceFile(FirstEpisode), FinishedAt, day: 1);

        (await Rows()).Should().BeEmpty();
    }

    [Fact]
    public async Task A_show_whose_last_playable_episode_is_half_way_stays()
    {
        Play(PlaceFile(FirstEpisode), EpisodeSeconds / 2, day: 1);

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
