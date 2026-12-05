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

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.Api.DTOs.Media;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Models.Users;
using Xunit;

namespace NoMercy.Tests.Api.Media;

[Trait("Category", "Unit")]
public class NextUpDtoTests
{
    private const int TvId = 4242;

    private static Episode BuildEpisode(
        int season,
        int number,
        int? time = null,
        string? playedAt = null,
        string duration = "00:40:00",
        bool onDisk = true
    )
    {
        Episode episode = new()
        {
            Id = (season * 100) + number,
            TvId = TvId,
            SeasonNumber = season,
            EpisodeNumber = number,
            Title = $"Episode {season}x{number}",
        };

        if (!onDisk)
            return episode;

        VideoFile file = new()
        {
            Id = Ulid.NewUlid(),
            Duration = duration,
            Folder = "/shows",
        };
        if (time is not null)
            file.UserData.Add(
                new() { Time = time, LastPlayedDate = playedAt ?? "2026-12-01T10:00:00Z" }
            );

        episode.VideoFiles.Add(file);
        return episode;
    }

    [Fact]
    public void ForShow_NothingWatched_StartsAtTheFirstEpisodeOnDiskAndSkipsSpecials()
    {
        NextUpDto? next = NextUpDto.ForShow(
            TvId,
            [BuildEpisode(0, 1), BuildEpisode(1, 2), BuildEpisode(1, 1), BuildEpisode(2, 1)]
        );

        next.Should().NotBeNull();
        next!.Kind.Should().Be("start");
        next.Season.Should().Be(1);
        next.Episode.Should().Be(1);
        next.Progress.Should().Be(0);
        next.MinutesLeft.Should().Be(40);
        next.Link.ToString().Should().Be($"/tv/{TvId}/watch?season=1&episode=1");
    }

    [Fact]
    public void ForShow_UnfinishedEpisode_ResumesItWithProgressAndMinutesLeft()
    {
        NextUpDto? next = NextUpDto.ForShow(
            TvId,
            [BuildEpisode(1, 1, time: 2400), BuildEpisode(2, 5, time: 600), BuildEpisode(2, 6)]
        );

        next!.Kind.Should().Be("resume");
        next.Season.Should().Be(2);
        next.Episode.Should().Be(5);
        next.Title.Should().Be("Episode 2x5");
        next.Progress.Should().Be(0.25);
        next.MinutesLeft.Should().Be(30);
        next.Link.ToString().Should().Be($"/tv/{TvId}/watch?season=2&episode=5");
    }

    [Fact]
    public void ForShow_TwoUnfinishedEpisodes_ResumesTheMostRecentlyPlayed()
    {
        NextUpDto? next = NextUpDto.ForShow(
            TvId,
            [
                BuildEpisode(1, 1, time: 300, playedAt: "2026-11-01T10:00:00Z"),
                BuildEpisode(1, 2, time: 300, playedAt: "2026-12-04T10:00:00Z"),
            ]
        );

        next!.Episode.Should().Be(2);
    }

    [Fact]
    public void ForShow_LastFinishedEpisode_PointsToTheEpisodeAfterIt()
    {
        NextUpDto? next = NextUpDto.ForShow(
            TvId,
            [BuildEpisode(1, 1, time: 2397), BuildEpisode(1, 2), BuildEpisode(1, 3)]
        );

        next!.Kind.Should().Be("next");
        next.Season.Should().Be(1);
        next.Episode.Should().Be(2);
        next.Progress.Should().Be(0);
    }

    [Fact]
    public void ForShow_NextEpisodeNotOnDisk_SkipsToTheNextOneThatIs()
    {
        NextUpDto? next = NextUpDto.ForShow(
            TvId,
            [BuildEpisode(1, 1, time: 2400), BuildEpisode(1, 2, onDisk: false), BuildEpisode(1, 3)]
        );

        next!.Episode.Should().Be(3);
    }

    [Fact]
    public void ForShow_FinishedTheLastEpisode_HasNothingNext()
    {
        NextUpDto? next = NextUpDto.ForShow(
            TvId,
            [BuildEpisode(1, 1, time: 2400), BuildEpisode(1, 2, time: 2400)]
        );

        next.Should().BeNull();
    }

    [Fact]
    public void ForShow_NothingOnDisk_HasNoNextUp()
    {
        NextUpDto.ForShow(TvId, [BuildEpisode(1, 1, onDisk: false)]).Should().BeNull();
    }

    private static Movie BuildMovie(int? time, string duration = "02:00:00")
    {
        Movie movie = new() { Id = 77, Title = "Made Up Film" };
        VideoFile file = new()
        {
            Id = Ulid.NewUlid(),
            Duration = duration,
            Folder = "/films",
        };
        if (time is not null)
            file.UserData.Add(new() { Time = time, LastPlayedDate = "2026-12-01T10:00:00Z" });

        movie.VideoFiles.Add(file);
        return movie;
    }

    [Fact]
    public void ForMovie_Started_ResumesWithProgress()
    {
        NextUpDto? next = NextUpDto.ForMovie(BuildMovie(time: 1800));

        next!.Kind.Should().Be("resume");
        next.Season.Should().BeNull();
        next.Episode.Should().BeNull();
        next.Title.Should().Be("Made Up Film");
        next.Progress.Should().Be(0.25);
        next.MinutesLeft.Should().Be(90);
        next.Link.ToString().Should().Be("/movie/77/watch");
    }

    [Fact]
    public void ForMovie_NeverStarted_IsNull()
    {
        NextUpDto.ForMovie(BuildMovie(time: null)).Should().BeNull();
    }

    [Fact]
    public void ForMovie_Finished_IsNull()
    {
        NextUpDto.ForMovie(BuildMovie(time: 7197)).Should().BeNull();
    }

    [Fact]
    public void Serialised_UsesSnakeCaseNames()
    {
        NextUpDto? next = NextUpDto.ForShow(TvId, [BuildEpisode(2, 5, time: 600)]);

        JObject json = JObject.Parse(JsonConvert.SerializeObject(next));

        json.Properties()
            .Select(property => property.Name)
            .Should()
            .BeEquivalentTo(
                "kind",
                "season",
                "episode",
                "title",
                "progress",
                "minutes_left",
                "link"
            );
    }
}
