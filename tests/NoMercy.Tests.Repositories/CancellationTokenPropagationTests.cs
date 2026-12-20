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
using Microsoft.Extensions.Logging.Abstractions;
using NoMercy.Data.Services;
using NoMercy.Database;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Queries.Collections;
using NoMercy.Database.Queries.Genres;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Database.Queries.Movies;
using NoMercy.Database.Queries.Specials;
using NoMercy.Database.Queries.TvShows;
using NoMercy.Tests.Repositories.Infrastructure;

namespace NoMercy.Tests.Repositories;

[Trait("Category", "Unit")]
public class CancellationTokenPropagationTests : IDisposable
{
    private readonly MediaContext _context;
    private readonly IDbContextFactory<MediaContext> _factory;
    private readonly SqliteConnection _factoryConnection;

    public CancellationTokenPropagationTests()
    {
        _context = TestMediaContextFactory.CreateSeededContext();
        (_factory, _factoryConnection) = TestMediaContextFactory.CreateSeededFactory();
    }

    [Fact]
    public async Task MovieRepository_GetMovieAsync_ThrowsWhenCancelled()
    {
        MovieQueries repository = new(_factory);
        CancellationTokenSource cts = new();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repository.GetMovieAsync(SeedConstants.UserId, 129, "en", "US", cts.Token)
        );
    }

    [Fact]
    public async Task MovieRepository_GetMovieAvailableAsync_ThrowsWhenCancelled()
    {
        MovieQueries repository = new(_factory);
        CancellationTokenSource cts = new();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repository.GetMovieAvailableAsync(SeedConstants.UserId, 129, cts.Token)
        );
    }

    [Fact]
    public async Task MovieRepository_GetMoviePlaylistAsync_ThrowsWhenCancelled()
    {
        MovieQueries repository = new(_factory);
        CancellationTokenSource cts = new();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repository.GetMoviePlaylistAsync(SeedConstants.UserId, 129, "en", "US", cts.Token)
        );
    }

    [Fact]
    public async Task MovieRepository_DeleteMovieAsync_ThrowsWhenCancelled()
    {
        TitleRemoval repository = new(_factory);
        CancellationTokenSource cts = new();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repository.DeleteMovieAsync(999999, cts.Token)
        );
    }

    [Fact]
    public async Task TvShowRepository_GetTvAvailableAsync_ThrowsWhenCancelled()
    {
        TvShowQueries repository = new(_factory);
        CancellationTokenSource cts = new();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repository.GetTvAvailableAsync(SeedConstants.UserId, 1396, cts.Token)
        );
    }

    [Fact]
    public async Task TvShowRepository_DeleteTvAsync_ThrowsWhenCancelled()
    {
        TitleRemoval repository = new(_factory);
        CancellationTokenSource cts = new();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repository.DeleteShowAsync(999999, cts.Token)
        );
    }

    [Fact]
    public async Task LibraryRepository_GetLibraries_ThrowsWhenCancelled()
    {
        LibraryRepository repository = new(_factory);
        CancellationTokenSource cts = new();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repository.GetLibraries(SeedConstants.UserId, cts.Token)
        );
    }

    [Fact]
    public async Task LibraryRepository_GetLibraryMovieCardsAsync_ThrowsWhenCancelled()
    {
        LibraryRepository repository = new(_factory);
        CancellationTokenSource cts = new();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repository.GetLibraryMovieCardsAsync(
                SeedConstants.UserId,
                SeedConstants.MovieLibraryId,
                "US",
                10,
                0,
                cts.Token
            )
        );
    }

    [Fact]
    public async Task LibraryRepository_GetLibraryTvCardsAsync_ThrowsWhenCancelled()
    {
        LibraryRepository repository = new(_factory);
        CancellationTokenSource cts = new();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repository.GetLibraryTvCardsAsync(
                SeedConstants.UserId,
                SeedConstants.TvLibraryId,
                "US",
                10,
                0,
                cts.Token
            )
        );
    }

    [Fact]
    public async Task CollectionQueries_GetCollectionsListAsync_ThrowsWhenCancelled()
    {
        CollectionQueries repository = new(_factory);
        CancellationTokenSource cts = new();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repository.GetCollectionsListAsync(SeedConstants.UserId, "en", "US", 10, 0, cts.Token)
        );
    }

    [Fact]
    public async Task GenreCatalogQueries_GetGenresWithCountsAsync_ThrowsWhenCancelled()
    {
        GenreCatalogQueries repository = new(_factory);
        CancellationTokenSource cts = new();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repository.GetGenresWithCountsAsync(SeedConstants.UserId, "en", 10, 0, cts.Token)
        );
    }

    [Fact]
    public async Task SpecialCatalogQueries_GetSpecialsAsync_ThrowsWhenCancelled()
    {
        SpecialCatalogQueries repository = new(_factory);
        CancellationTokenSource cts = new();
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repository.GetSpecialsAsync(SeedConstants.UserId, "en", 10, 0, cts.Token)
        );
    }

    [Fact]
    public async Task MovieRepository_GetMovieAsync_WorksWithDefaultToken()
    {
        MovieQueries repository = new(_factory);

        Movie? movie = await repository.GetMovieAsync(SeedConstants.UserId, 129, "en", "US");

        Assert.NotNull(movie);
        Assert.Equal("Spirited Away", movie.Title);
    }

    [Fact]
    public async Task TvShowRepository_GetTvAvailableAsync_WorksWithDefaultToken()
    {
        TvShowQueries repository = new(_factory);

        bool available = await repository.GetTvAvailableAsync(SeedConstants.UserId, 1399);

        Assert.True(available);
    }

    public void Dispose()
    {
        _context.Dispose();
        _factoryConnection.Dispose();
    }
}
