// -----------------------------------------------------------------------------
//  Copyright (c) 2024-present NoMercy Entertainment. All rights reserved.
//
//  This file is part of NoMercy MediaServer, source-available software (NOT open
//  source). Personal use and contributions are welcome; distribution, resale,
//  relicensing, and commercial exploitation are prohibited without explicit
//  written consent. See LICENSE for full terms. Distributed WITHOUT ANY WARRANTY.
//  SPDX-License-Identifier: LicenseRef-NoMercy-Proprietary
// -----------------------------------------------------------------------------

using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Queries.Encoder;

namespace NoMercy.Tests.Database.Queries.Encoder;

public sealed class EncodeMediaQueriesTests
{
    private const int MovieId = 101;
    private const int EpisodeId = 102;
    private const int ShowId = 103;
    private const string ShowTitle = "Example Show";

    [Fact]
    public async Task Movie_registration_accepts_only_a_movie_file_for_that_id()
    {
        using InMemoryMedia media = Files();
        await using MediaContext context = media.CreateDbContext();

        (await context.HasMovieVideoFileAsync(MovieId)).Should().BeTrue();
        (await context.HasMovieVideoFileAsync(EpisodeId)).Should().BeFalse();
    }

    [Fact]
    public async Task Episode_registration_accepts_only_an_episode_file_for_that_id()
    {
        using InMemoryMedia media = Files();
        await using MediaContext context = media.CreateDbContext();

        (await context.HasEpisodeVideoFileAsync(EpisodeId)).Should().BeTrue();
        (await context.HasEpisodeVideoFileAsync(MovieId)).Should().BeFalse();
    }

    [Fact]
    public async Task Encode_movie_lookup_includes_adult_movies_and_keeps_tracking()
    {
        using InMemoryMedia media = new(
            new Movie
            {
                Id = MovieId,
                Title = "Example Film",
                Adult = true,
            }
        );
        await using MediaContext context = media.CreateDbContext();

        Movie? movie = await context.FindMovieForEncodeAsync(MovieId);

        Assert.NotNull(movie);
        movie
            .Should()
            .BeSameAs(context.ChangeTracker.Entries<Movie>().Should().ContainSingle().Which.Entity);
        movie.Title.Should().Be("Example Film");
    }

    [Fact]
    public async Task Encode_episode_lookup_loads_the_parent_show_and_keeps_tracking()
    {
        using InMemoryMedia media = new(
            new Tv { Id = ShowId, Title = ShowTitle },
            new Episode { Id = EpisodeId, TvId = ShowId }
        );
        await using MediaContext context = media.CreateDbContext();

        Episode? episode = await context.FindEpisodeForEncodeAsync(EpisodeId);

        Assert.NotNull(episode);
        episode.Tv.Title.Should().Be(ShowTitle);
        context
            .ChangeTracker.Entries<Episode>()
            .Should()
            .ContainSingle()
            .Which.State.Should()
            .Be(EntityState.Unchanged);
    }

    private static InMemoryMedia Files() =>
        new(
            new VideoFile { MovieId = MovieId, Filename = "movie.m3u8" },
            new VideoFile { EpisodeId = EpisodeId, Filename = "episode.m3u8" }
        );
}
