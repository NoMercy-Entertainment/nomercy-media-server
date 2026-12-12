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
using NoMercy.Api.DTOs.Media.Components;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Models.Users;
using Xunit;

namespace NoMercy.Tests.Api.Media.Components;

[Trait("Category", "Unit")]
public class ContinueWatchingCardWhatPlaysTests
{
    private static UserData StoppedEpisode(int time, string duration) =>
        new()
        {
            TvId = 1399,
            Tv = new() { Id = 1399, Title = "Game of Thrones" },
            Time = time,
            VideoFile = new()
            {
                Duration = duration,
                Episode = new() { SeasonNumber = 2, EpisodeNumber = 5, Title = "The Ghost of Harrenhal" },
            },
        };

    [Fact]
    public void StoppedEpisode_SendsProgressPercentAndMinutesLeft()
    {
        JObject card = JObject.FromObject(new CardData(StoppedEpisode(1200, "00:50:00"), "US"));

        card.Value<double?>("progress_percent").Should().BeApproximately(40, 0.001);
        card.Value<int?>("remaining_minutes").Should().Be(30);
    }

    [Fact]
    public void StoppedEpisode_SendsSeasonEpisodeAndTitleOfWhatPlays()
    {
        JObject card = JObject.FromObject(new CardData(StoppedEpisode(1200, "00:50:00"), "US"));

        card.Value<int?>("season_number").Should().Be(2);
        card.Value<int?>("episode_number").Should().Be(5);
        card.Value<string>("episode_title").Should().Be("The Ghost of Harrenhal");
    }

    [Fact]
    public void Movie_SendsMinutesLeftButNoEpisode()
    {
        UserData ud = new()
        {
            MovieId = 129,
            Movie = new() { Id = 129, Title = "Spirited Away" },
            Time = 1800,
            VideoFile = new() { Duration = "01:00:00" },
        };

        JObject card = JObject.FromObject(new CardData(ud, "US"));

        card.Value<int?>("remaining_minutes").Should().Be(30);
        card.ContainsKey("episode_number").Should().BeFalse();
    }
}
