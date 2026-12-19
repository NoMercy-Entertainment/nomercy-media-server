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

using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Common;
using NoMercy.Database.Queries.Genres;
using NoMercy.Tests.Repositories.Infrastructure;

namespace NoMercy.Tests.Repositories;

[Trait("Category", "Characterization")]
public class GenreCatalogQueriesTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly GenreCatalogQueries _repository;

    public GenreCatalogQueriesTests()
    {
        (IDbContextFactory<MediaContext> factory, _connection) =
            TestMediaContextFactory.CreateSeededFactory();
        _repository = new(factory);
    }

    [Fact]
    public async Task GetGenreAsync_ReturnsGenre_WhenUserHasAccess()
    {
        Genre? genre = await _repository.GetGenreAsync(SeedConstants.UserId, 18, "en", "US", 10, 0);

        Assert.NotNull(genre);
        Assert.Equal("Drama", genre.Name);
    }

    [Fact]
    public async Task GetGenreAsync_ReturnsNull_WhenGenreDoesNotExist()
    {
        Genre? genre = await _repository.GetGenreAsync(
            SeedConstants.UserId,
            999,
            "en",
            "US",
            10,
            0
        );

        Assert.Null(genre);
    }

    [Fact]
    public async Task GetGenreAsync_IncludesMoviesForUser()
    {
        Genre? genre = await _repository.GetGenreAsync(SeedConstants.UserId, 18, "en", "US", 10, 0);

        Assert.NotNull(genre);
        Assert.NotEmpty(genre.GenreMovies);
    }

    [Fact]
    public async Task GetGenreAsync_IncludesTvShowsForUser()
    {
        Genre? genre = await _repository.GetGenreAsync(SeedConstants.UserId, 18, "en", "US", 10, 0);

        Assert.NotNull(genre);
        Assert.NotEmpty(genre.GenreTvShows);
    }

    [Fact]
    public async Task GetGenres_ReturnsGenresForUser()
    {
        List<Genre> genres = await _repository.GetGenres(SeedConstants.UserId, "en", 10, 0);

        Assert.Equal(2, genres.Count);
        Assert.Contains(genres, g => g.Name == "Action");
        Assert.Contains(genres, g => g.Name == "Drama");
    }

    [Fact]
    public async Task GetGenres_ReturnsEmpty_WhenUserHasNoAccess()
    {
        List<Genre> genres = await _repository.GetGenres(SeedConstants.OtherUserId, "en", 10, 0);

        Assert.Empty(genres);
    }

    [Fact]
    public async Task GetGenresWithCountsAsync_ReturnsCorrectCounts()
    {
        List<GenreWithCountsDto> genres = await _repository.GetGenresWithCountsAsync(
            SeedConstants.UserId,
            "en",
            10,
            0
        );

        GenreWithCountsDto? dramaGenre = genres.FirstOrDefault(g => g.Name == "Drama");
        Assert.NotNull(dramaGenre);
        Assert.Equal(2, dramaGenre.TotalMovies);
        Assert.Equal(1, dramaGenre.TotalTvShows);
        Assert.Equal(2, dramaGenre.MoviesWithVideo);
        Assert.Equal(1, dramaGenre.TvShowsWithVideo);

        GenreWithCountsDto? actionGenre = genres.FirstOrDefault(g => g.Name == "Action");
        Assert.NotNull(actionGenre);
        Assert.Equal(1, actionGenre.TotalMovies);
        Assert.Equal(0, actionGenre.TotalTvShows);
    }

    [Fact]
    public async Task GetGenres_RespectsPageAndTake()
    {
        List<Genre> genres = await _repository.GetGenres(SeedConstants.UserId, "en", 1, 0);

        Assert.Single(genres);
    }

    public void Dispose()
    {
        _connection.Dispose();
    }
}
