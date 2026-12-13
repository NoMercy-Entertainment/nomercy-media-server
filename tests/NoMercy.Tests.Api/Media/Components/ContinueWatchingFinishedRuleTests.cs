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

using Newtonsoft.Json.Linq;
using NoMercy.Api.DTOs.Media;
using NoMercy.Api.DTOs.Media.Components;
using NoMercy.Api.Services;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Models.Users;
using Xunit;

namespace NoMercy.Tests.Api.Media.Components;

[Trait("Category", "Unit")]
public class ContinueWatchingFinishedRuleTests
{
    private const string Duration = "00:50:00";
    private const int TvId = 1399;

    private static Episode OnDisk(int season, int number, VideoFile file)
    {
        Episode episode = new()
        {
            Id = (season * 100) + number,
            TvId = TvId,
            SeasonNumber = season,
            EpisodeNumber = number,
            Title = $"Episode {season}x{number}",
        };
        file.Folder = "/shows";
        file.Duration = Duration;
        file.Episode = episode;
        episode.VideoFiles.Add(file);
        return episode;
    }

    private static UserData StoppedAt(int time, bool lastEpisode)
    {
        VideoFile playing = new() { Id = Ulid.NewUlid() };
        Episode current = OnDisk(2, 5, playing);
        Tv tv = new() { Id = TvId, Title = "Game of Thrones" };
        tv.Episodes.Add(current);
        if (!lastEpisode)
            tv.Episodes.Add(OnDisk(2, 6, new() { Id = Ulid.NewUlid() }));

        return new()
        {
            TvId = TvId,
            Tv = tv,
            Time = time,
            VideoFileId = playing.Id,
            VideoFile = playing,
        };
    }

    [Theory]
    [InlineData(2399, true)]
    [InlineData(2400, true)]
    [InlineData(2849, true)]
    [InlineData(2850, false)]
    public void KeepsInContinueWatching_LastEpisode_LeavesAtNinetyFivePercent(
        int time,
        bool expected
    )
    {
        HomeService
            .KeepsInContinueWatching(StoppedAt(time, lastEpisode: true))
            .Should()
            .Be(expected);
    }

    [Fact]
    public void KeepsInContinueWatching_EpisodeWithMoreAfterIt_StaysWhenFinished()
    {
        HomeService.KeepsInContinueWatching(StoppedAt(2900, lastEpisode: false)).Should().BeTrue();
    }

    [Fact]
    public void Card_FinishedEpisodeWithNextOnDisk_PointsAtTheNextEpisodeFromTheStart()
    {
        JObject card = JObject.FromObject(new CardData(StoppedAt(2900, lastEpisode: false), "US"));

        card.Value<int?>("season_number").Should().Be(2);
        card.Value<int?>("episode_number").Should().Be(6);
        card.Value<double?>("progress_percent").Should().Be(0);
        card.Value<int?>("remaining_minutes").Should().Be(50);
        card["link"]!.ToString().Should().Be($"/tv/{TvId}/watch?season=2&episode=6");
    }

    [Fact]
    public void Card_UnfinishedEpisode_LinksToTheEpisodeThatPlaysAtTheSavedPosition()
    {
        JObject card = JObject.FromObject(new CardData(StoppedAt(1200, lastEpisode: false), "US"));

        card.Value<int?>("episode_number").Should().Be(5);
        card.Value<double?>("progress_percent").Should().BeApproximately(40, 0.001);
        card["link"]!.ToString().Should().Be($"/tv/{TvId}/watch?season=2&episode=5");
    }

    [Fact]
    public void NextUp_EpisodeAtNinetyFivePercent_IsFinishedAndPointsToTheNext()
    {
        VideoFile first = new() { Id = Ulid.NewUlid() };
        first.UserData.Add(new() { Time = 2850, LastPlayedDate = "2026-12-01T10:00:00Z" });
        Episode one = OnDisk(1, 1, first);
        Episode two = OnDisk(1, 2, new() { Id = Ulid.NewUlid() });

        NextUpDto? next = NextUpDto.ForShow(TvId, [one, two]);

        next!.Kind.Should().Be("next");
        next.Episode.Should().Be(2);
    }
}
