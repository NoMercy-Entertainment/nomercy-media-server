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
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NoMercy.Data.Repositories;
using NoMercy.Database;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Progress;
using NoMercy.NmSystem.Domain;
using NoMercy.Tests.Repositories.Infrastructure;

namespace NoMercy.Tests.Repositories;

public class WatchHistoryRepositoryTests : IDisposable
{
    private const int MovieId = 129;
    private const int TvId = 1399;
    private const int MovieSeconds = 6000;

    private readonly IDbContextFactory<MediaContext> _factory;
    private readonly SqliteConnection _connection;
    private readonly UserDataRepository _userData;
    private readonly WatchHistoryQueries _history;
    private readonly WatchHistoryEdits _edits;

    public WatchHistoryRepositoryTests()
    {
        (_factory, _connection) = TestMediaContextFactory.CreateSeededFactory();
        using MediaContext context = _factory.CreateDbContext();
        context
            .VideoFiles.Where(file =>
                file.Id == SeedConstants.MovieVideoFile1Id
                || file.Id == SeedConstants.TvVideoFile1Id
                || file.Id == SeedConstants.TvVideoFile2Id
            )
            .ExecuteUpdate(setters => setters.SetProperty(file => file.Duration, "01:40:00"));
        _userData = new(_factory);
        _history = new(_factory);
        _edits = new(_factory);
    }

    public void Dispose()
    {
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }

    private Task<bool> ReportMovieTimeAsync(int seconds) =>
        _userData.UpsertWatchProgressAsync(
            new(
                SeedConstants.UserId,
                MediaTypes.MovieMediaType,
                MovieId.ToString(),
                MovieId,
                SeedConstants.MovieVideoFile1Id,
                seconds,
                null,
                null,
                null
            )
        );

    private async Task AddOtherUsersWatchedMovieAsync()
    {
        await using MediaContext context = await _factory.CreateDbContextAsync();
        context.Users.Add(
            new()
            {
                Id = SeedConstants.OtherUserId,
                Email = "other@example.invalid",
                Name = "Other User",
            }
        );
        context.WatchHistory.Add(
            new()
            {
                UserId = SeedConstants.OtherUserId,
                VideoFileId = SeedConstants.MovieVideoFile1Id,
                Type = MediaTypes.MovieMediaType,
                MovieId = MovieId,
            }
        );
        await context.SaveChangesAsync();
    }

    private async Task<int> RowCountAsync(Guid userId)
    {
        await using MediaContext context = await _factory.CreateDbContextAsync();
        return await context.WatchHistory.CountAsync(row => row.UserId == userId);
    }

    [Fact]
    public async Task UpsertWatchProgress_CrossingTheMovieCutoff_AddsOneHistoryRow()
    {
        await ReportMovieTimeAsync(MovieSeconds / 2);
        (await RowCountAsync(SeedConstants.UserId)).Should().Be(0);

        await ReportMovieTimeAsync(5400);

        (await RowCountAsync(SeedConstants.UserId)).Should().Be(1);
    }

    [Fact]
    public async Task UpsertWatchProgress_StayingPastTheCutoff_DoesNotAddASecondRow()
    {
        await ReportMovieTimeAsync(5400);
        await ReportMovieTimeAsync(5700);
        await ReportMovieTimeAsync(5990);

        (await RowCountAsync(SeedConstants.UserId)).Should().Be(1);
    }

    [Fact]
    public async Task UpsertWatchProgress_RewatchCrossingTheCutoffAgain_AddsASecondRow()
    {
        await ReportMovieTimeAsync(5500);
        await ReportMovieTimeAsync(30);
        await ReportMovieTimeAsync(5500);

        WatchStatus status = await _history.GetStatusAsync(
            SeedConstants.UserId,
            MediaTypes.MovieMediaType,
            MovieId,
            null
        );

        status.PlayCount.Should().Be(2);
        status.Watched.Should().BeTrue();
    }

    [Fact]
    public async Task GetStatus_AfterTheResumePointIsHidden_StillReportsWatched()
    {
        await ReportMovieTimeAsync(5500);

        await _userData.RemoveForItemAsync(
            SeedConstants.UserId,
            MediaTypes.MovieMediaType,
            MovieId,
            null
        );

        WatchStatus status = await _history.GetStatusAsync(
            SeedConstants.UserId,
            MediaTypes.MovieMediaType,
            MovieId,
            null
        );
        status.Watched.Should().BeTrue();
        status.PlayCount.Should().Be(1);
    }

    [Fact]
    public async Task GetStatus_AnotherUsersHistory_IsNotCounted()
    {
        await AddOtherUsersWatchedMovieAsync();

        WatchStatus status = await _history.GetStatusAsync(
            SeedConstants.UserId,
            MediaTypes.MovieMediaType,
            MovieId,
            null
        );

        status.Watched.Should().BeFalse();
        status.PlayCount.Should().Be(0);
    }

    [Fact]
    public async Task MarkSeen_Movie_AddsARowAndLeavesTheResumePointAlone()
    {
        await ReportMovieTimeAsync(1200);

        int? added = await _edits.MarkSeenAsync(
            SeedConstants.UserId,
            MediaTypes.MovieMediaType,
            MovieId
        );

        added.Should().Be(1);
        await using MediaContext context = await _factory.CreateDbContextAsync();
        UserData resume = await context.UserData.SingleAsync(row =>
            row.UserId == SeedConstants.UserId && row.VideoFileId == SeedConstants.MovieVideoFile1Id
        );
        resume.Time.Should().Be(1200);
        resume.RemovedFromContinueWatching.Should().BeFalse();
    }

    [Fact]
    public async Task MarkSeen_AlreadyWatchedMovie_AddsNothing()
    {
        await _edits.MarkSeenAsync(SeedConstants.UserId, MediaTypes.MovieMediaType, MovieId);

        int? added = await _edits.MarkSeenAsync(
            SeedConstants.UserId,
            MediaTypes.MovieMediaType,
            MovieId
        );

        added.Should().Be(0);
    }

    [Fact]
    public async Task MarkSeen_UnknownMovie_ReturnsNull()
    {
        int? added = await _edits.MarkSeenAsync(
            SeedConstants.UserId,
            MediaTypes.MovieMediaType,
            999999
        );

        added.Should().BeNull();
    }

    [Fact]
    public async Task ClearSeen_RemovesTheMarkAndKeepsOtherUsersRows()
    {
        await _edits.MarkSeenAsync(SeedConstants.UserId, MediaTypes.MovieMediaType, MovieId);
        await AddOtherUsersWatchedMovieAsync();

        int removed = await _edits.ClearSeenAsync(
            SeedConstants.UserId,
            MediaTypes.MovieMediaType,
            MovieId,
            null
        );

        removed.Should().Be(1);
        (await RowCountAsync(SeedConstants.UserId)).Should().Be(0);
        (await RowCountAsync(SeedConstants.OtherUserId)).Should().Be(1);
    }

    [Fact]
    public async Task GetStatus_Show_NeedsEveryEpisodeWithAFile()
    {
        await _edits.MarkSeenAsync(SeedConstants.UserId, MediaTypes.TvMediaType, TvId);
        await using (MediaContext context = await _factory.CreateDbContextAsync())
        {
            await context.WatchHistory.Where(row => row.EpisodeId == 62086).ExecuteDeleteAsync();
        }

        WatchStatus partial = await _history.GetStatusAsync(
            SeedConstants.UserId,
            MediaTypes.TvMediaType,
            TvId,
            null
        );
        await _edits.MarkSeenAsync(SeedConstants.UserId, MediaTypes.TvMediaType, TvId);
        WatchStatus full = await _history.GetStatusAsync(
            SeedConstants.UserId,
            MediaTypes.TvMediaType,
            TvId,
            null
        );

        partial.Watched.Should().BeFalse();
        partial.PlayCount.Should().Be(0);
        full.Watched.Should().BeTrue();
        full.PlayCount.Should().Be(1);
    }
}
