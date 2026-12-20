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
using NoMercy.Database.Queries.Recommendations;

namespace NoMercy.Tests.Repositories.Services.Recommendations;

[Trait("Category", "Unit")]
public class RecommendationScoringTests
{
    [Fact]
    public void TitleFamily_GroupsTitlesSharingMostOfTheShorterTitle()
    {
        List<string> families = [];

        string first = TitleFamily.Assign("Tom and Jerry: The Movie", families);
        string second = TitleFamily.Assign("Tom and Jerry: Willy Wonka", families);
        string other = TitleFamily.Assign("Ice Age", families);

        second.Should().Be(first);
        other.Should().Be("Ice Age");
        families.Should().Equal("Tom and Jerry: The Movie", "Ice Age");
    }

    [Fact]
    public void MergeCandidates_SameTitleFromTwoLists_AddsSourcesTogether()
    {
        List<RecommendationCandidateDto> merged = RecommendationScoring.MergeCandidates(
            [
                new()
                {
                    MediaId = 1,
                    MediaType = "movie",
                    SourceCount = 1,
                    SourceIds = [new SourceKey("movie", 10)],
                },
            ],
            [
                new()
                {
                    MediaId = 1,
                    MediaType = "movie",
                    SourceCount = 2,
                    SourceIds =
                    [
                        new SourceKey("movie", 10),
                        new SourceKey("movie", 11),
                    ],
                },
            ],
            [
                new()
                {
                    MediaId = 1,
                    MediaType = "tv",
                    SourceCount = 1,
                    SourceIds = [new SourceKey("tv", 12)],
                },
            ]
        );

        merged.Should().HaveCount(2);
        RecommendationCandidateDto movie = merged.Single(c => c.MediaType == "movie");
        movie.SourceCount.Should().Be(3);
        movie
            .SourceIds.Should()
            .BeEquivalentTo([
                new SourceKey("movie", 10),
                new SourceKey("movie", 11),
            ]);
    }

    [Fact]
    public void BuildProfile_NormalisesGenreWeightsAndCollectsFavorites()
    {
        UserAffinityProfile profile = RecommendationScoring.BuildProfile([
            new UserAffinitySourceDto
            {
                ItemId = 129,
                MediaType = "movie",
                Rating = 10,
                IsFavorited = true,
                GenreIds = [16],
            },
            new UserAffinitySourceDto
            {
                ItemId = 1399,
                MediaType = "tv",
                GenreIds = [18],
            },
        ]);

        profile.GenreAffinity[16].Should().Be(1.0);
        profile.GenreAffinity[18].Should().BeApproximately(1.0 / 3.0, 0.0001);
        profile.FavoritedMovieIds.Should().Equal(129);
        profile.FavoritedTvIds.Should().BeEmpty();
        profile
            .SourceItems.Keys.Should()
            .BeEquivalentTo([
                new SourceKey("movie", 129),
                new SourceKey("tv", 1399),
            ]);
    }

    [Fact]
    public void BuildProfile_KeepsAMovieAndAShowThatShareATmdbId()
    {
        UserAffinityProfile profile = RecommendationScoring.BuildProfile([
            new UserAffinitySourceDto
            {
                ItemId = 1399,
                MediaType = "movie",
                Title = "A movie",
                IsFavorited = true,
            },
            new UserAffinitySourceDto
            {
                ItemId = 1399,
                MediaType = "tv",
                Title = "A show",
                Rating = 9,
            },
        ]);

        profile
            .SourceItems.Keys.Should()
            .BeEquivalentTo([
                new SourceKey("movie", 1399),
                new SourceKey("tv", 1399),
            ]);
        profile
            .SourceItems.Values.Select(s => s.Title)
            .Should()
            .BeEquivalentTo("A movie", "A show");
    }

    [Fact]
    public void SelectWithDiversity_GivesEveryTypeItsFloorBeforeTheBestScores()
    {
        List<(string Type, double Score)> scored =
        [
            ("movie", 9),
            ("movie", 8),
            ("movie", 7),
            ("tv", 1),
        ];

        List<(string Type, double Score)> picked = RecommendationScoring.SelectWithDiversity(
            scored,
            take: 2,
            item => item.Type,
            item => item.Score
        );

        picked.Should().Equal(("movie", 9), ("tv", 1));
    }

    [Fact]
    public void HighSignalKeywordMaps_KeepsOnlyStrongSignalsAndSplitsByType()
    {
        UserAffinityProfile profile = new()
        {
            SourceItems = new()
            {
                [new SourceKey("movie", 1)] = new()
                {
                    ItemId = 1,
                    MediaType = "movie",
                    IsFavorited = true,
                    KeywordIds = [100],
                },
                [new SourceKey("tv", 2)] = new()
                {
                    ItemId = 2,
                    MediaType = "tv",
                    TimeWatched = 60,
                    Duration = 100,
                    KeywordIds = [200],
                },
                [new SourceKey("anime", 3)] = new()
                {
                    ItemId = 3,
                    MediaType = "anime",
                    Rating = 7,
                    KeywordIds = [300],
                },
                [new SourceKey("movie", 4)] = new()
                {
                    ItemId = 4,
                    MediaType = "movie",
                    Rating = 5,
                    TimeWatched = 10,
                    Duration = 100,
                    KeywordIds = [400],
                },
                [new SourceKey("movie", 5)] = new()
                {
                    ItemId = 5,
                    MediaType = "movie",
                    IsFavorited = true,
                },
            },
        };

        (
            Dictionary<SourceKey, List<int>> movie,
            Dictionary<SourceKey, List<int>> tv,
            Dictionary<SourceKey, List<int>> anime
        ) = RecommendationScoring.HighSignalKeywordMaps(profile);

        movie.Keys.Should().Equal(new SourceKey("movie", 1));
        tv.Keys.Should().Equal(new SourceKey("tv", 2));
        anime.Keys.Should().Equal(new SourceKey("anime", 3));
    }
}
