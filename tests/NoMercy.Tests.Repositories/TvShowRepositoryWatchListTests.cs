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
using NoMercy.Data.Repositories;
using NoMercy.Database;
using NoMercy.Database.Models.Users;
using NoMercy.Tests.Repositories.Infrastructure;

namespace NoMercy.Tests.Repositories;

/// <summary>
/// POST tv/{id}/watch-list is backed by TvShowRepository.AddToWatchListAsync.
/// The seed has one UserData row for show 1399: season 1 episode 1, Time 2400.
/// A watch-list entry is a WatchListItems row; the resume rows are never touched.
/// </summary>
[Trait("Category", "Characterization")]
public class TvShowRepositoryWatchListTests : IDisposable
{
    private const int ShowId = 1399;
    private static readonly Ulid SeededFirstEpisodeRowId = Ulid.Parse("01JBBC0000000000000000TVSH");

    private readonly IDbContextFactory<MediaContext> _factory;
    private readonly SqliteConnection _connection;
    private readonly TvShowRepository _repository;

    public TvShowRepositoryWatchListTests()
    {
        (_factory, _connection) = TestMediaContextFactory.CreateSeededFactory();
        _repository = new(_factory, new StubMediaTypeClassifier());
    }

    public void Dispose()
    {
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }

    private async Task<List<UserData>> ShowRowsAsync()
    {
        await using MediaContext context = await _factory.CreateDbContextAsync();
        return await context
            .UserData.AsNoTracking()
            .Where(ud => ud.UserId == SeedConstants.UserId && ud.TvId == ShowId)
            .ToListAsync();
    }

    private async Task<int> ListedCountAsync()
    {
        await using MediaContext context = await _factory.CreateDbContextAsync();
        return await context.WatchListItems.CountAsync(w =>
            w.UserId == SeedConstants.UserId && w.TvId == ShowId
        );
    }

    [Fact]
    public async Task AddToWatchList_Add_LeavesTheFirstEpisodeRowAsItWas()
    {
        bool result = await _repository.AddToWatchListAsync(
            ShowId,
            SeedConstants.UserId,
            add: true
        );

        Assert.True(result);
        Assert.Equal(1, await ListedCountAsync());
        UserData row = Assert.Single(await ShowRowsAsync());
        Assert.Equal(SeededFirstEpisodeRowId, row.Id);
        Assert.False(row.RemovedFromContinueWatching);
        Assert.Equal(2400, row.Time);
    }

    [Fact]
    public async Task AddToWatchList_Add_ReturnsFalse_WhenTheShowDoesNotExist()
    {
        bool result = await _repository.AddToWatchListAsync(
            987_654,
            SeedConstants.UserId,
            add: true
        );

        Assert.False(result);
    }

    [Fact]
    public async Task AddToWatchList_Remove_KeepsEveryEpisodesResumePoint_AndTheyStayVisible()
    {
        await AddSecondEpisodeRowAsync();
        await _repository.AddToWatchListAsync(ShowId, SeedConstants.UserId, add: true);

        bool result = await _repository.AddToWatchListAsync(
            ShowId,
            SeedConstants.UserId,
            add: false
        );

        Assert.True(result);
        Assert.Equal(0, await ListedCountAsync());
        List<UserData> after = await ShowRowsAsync();
        Assert.Equal(2, after.Count);
        Assert.All(after, row => Assert.False(row.RemovedFromContinueWatching));
        Assert.Contains(after, row => row.Time == 2400);
        Assert.Contains(after, row => row.Time == 1200);
    }

    [Fact]
    public async Task AddToWatchList_Remove_LeavesOtherItemsListed()
    {
        await _repository.AddToWatchListAsync(ShowId, SeedConstants.UserId, add: false);

        await using MediaContext context = await _factory.CreateDbContextAsync();
        List<UserData> movieRows = await context
            .UserData.AsNoTracking()
            .Where(ud => ud.UserId == SeedConstants.UserId && ud.MovieId == 129)
            .ToListAsync();
        Assert.Equal(2, movieRows.Count);
        Assert.All(movieRows, row => Assert.False(row.RemovedFromContinueWatching));
    }

    private async Task AddSecondEpisodeRowAsync()
    {
        await using MediaContext context = await _factory.CreateDbContextAsync();
        context.UserData.Add(
            new()
            {
                UserId = SeedConstants.UserId,
                TvId = ShowId,
                VideoFileId = SeedConstants.TvVideoFile2Id,
                Type = "tv",
                Time = 1200,
                LastPlayedDate = "2026-02-03T14:00:00Z",
            }
        );
        await context.SaveChangesAsync();
    }
}
