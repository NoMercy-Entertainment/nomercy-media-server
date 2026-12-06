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
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.Users;
using NoMercy.Tests.Repositories.Infrastructure;

namespace NoMercy.Tests.Repositories;

[Trait("Category", "Characterization")]
public class WatchListContinueWatchingTests : IDisposable
{
    private const int PlayableMovieId = 9001;
    private const int FilelessMovieId = 9002;
    private const int StartedTvId = 1399;

    private readonly IDbContextFactory<MediaContext> _factory;
    private readonly SqliteConnection _connection;

    public WatchListContinueWatchingTests()
    {
        (_factory, _connection) = TestMediaContextFactory.CreateSeededFactory();
        SeedMoviesAsync().GetAwaiter().GetResult();
    }

    public void Dispose()
    {
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task GetContinueWatching_WatchListedMovieWithFile_ShowsAtTimeZero()
    {
        await AddWatchListItemAsync(SeedConstants.UserId, movieId: PlayableMovieId);

        HashSet<UserData> cards = await GetContinueWatchingAsync(SeedConstants.UserId);

        UserData card = cards.Should().ContainSingle(ud => ud.MovieId == PlayableMovieId).Subject;
        card.Time.Should().Be(0);
        card.Movie!.Id.Should().Be(PlayableMovieId);
        card.VideoFile.Folder.Should().NotBeNull();
    }

    [Fact]
    public async Task GetContinueWatching_WatchListedMovieWithoutFile_DoesNotShow()
    {
        await AddWatchListItemAsync(SeedConstants.UserId, movieId: FilelessMovieId);

        HashSet<UserData> cards = await GetContinueWatchingAsync(SeedConstants.UserId);

        cards.Should().NotContain(ud => ud.MovieId == FilelessMovieId);
    }

    [Fact]
    public async Task GetContinueWatching_WatchListedTvWithProgress_ShowsOnceFromProgressRow()
    {
        await AddWatchListItemAsync(SeedConstants.UserId, tvId: StartedTvId);

        HashSet<UserData> cards = await GetContinueWatchingAsync(SeedConstants.UserId);

        UserData card = cards.Should().ContainSingle(ud => ud.TvId == StartedTvId).Subject;
        card.Time.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task GetContinueWatching_WatchListedTvWithOnlyHiddenProgress_DoesNotShow()
    {
        await AddWatchListItemAsync(SeedConstants.UserId, tvId: StartedTvId);
        await using (MediaContext context = await _factory.CreateDbContextAsync())
        {
            await context
                .UserData.Where(ud => ud.UserId == SeedConstants.UserId && ud.TvId == StartedTvId)
                .ExecuteUpdateAsync(s =>
                    s.SetProperty(ud => ud.RemovedFromContinueWatching, true)
                        .SetProperty(ud => ud.Time, 1200)
                );
        }

        HashSet<UserData> cards = await GetContinueWatchingAsync(SeedConstants.UserId);

        cards.Should().NotContain(ud => ud.TvId == StartedTvId);
    }

    [Fact]
    public async Task GetContinueWatching_AnotherUsersWatchList_DoesNotShow()
    {
        await AddWatchListItemAsync(SeedConstants.OtherUserId, movieId: PlayableMovieId);

        HashSet<UserData> cards = await GetContinueWatchingAsync(SeedConstants.UserId);

        cards.Should().NotContain(ud => ud.MovieId == PlayableMovieId);
    }

    [Fact]
    public async Task GetContinueWatching_WatchListCard_SortsByWhenItWasAdded()
    {
        await AddWatchListItemAsync(SeedConstants.UserId, movieId: PlayableMovieId);

        List<UserData> cards = [.. await GetContinueWatchingAsync(SeedConstants.UserId)];

        cards.First().MovieId.Should().Be(PlayableMovieId);
    }

    [Fact]
    public async Task RemoveWatchListCard_CardWithoutProgress_DeletesTheWatchListItem()
    {
        await AddWatchListItemAsync(SeedConstants.UserId, movieId: PlayableMovieId);
        UserDataRepository repository = new(_factory);

        int removed = await repository.RemoveWatchListCardAsync(
            SeedConstants.UserId,
            "movie",
            PlayableMovieId,
            null
        );

        removed.Should().Be(1);
        await using MediaContext context = await _factory.CreateDbContextAsync();
        (await context.WatchListItems.AnyAsync(w => w.MovieId == PlayableMovieId))
            .Should()
            .BeFalse();
        (await GetContinueWatchingAsync(SeedConstants.UserId))
            .Should()
            .NotContain(ud => ud.MovieId == PlayableMovieId);
    }

    [Fact]
    public async Task RemoveWatchListCard_TitleWithVisibleProgress_KeepsTheWatchListItem()
    {
        await AddWatchListItemAsync(SeedConstants.UserId, tvId: StartedTvId);
        UserDataRepository repository = new(_factory);

        int removed = await repository.RemoveWatchListCardAsync(
            SeedConstants.UserId,
            "tv",
            StartedTvId,
            null
        );

        removed.Should().Be(0);
        await using MediaContext context = await _factory.CreateDbContextAsync();
        (await context.WatchListItems.AnyAsync(w => w.TvId == StartedTvId)).Should().BeTrue();
    }

    [Fact]
    public async Task RemoveWatchListCard_AnotherUsersItem_IsLeftAlone()
    {
        await AddWatchListItemAsync(SeedConstants.OtherUserId, movieId: PlayableMovieId);
        UserDataRepository repository = new(_factory);

        int removed = await repository.RemoveWatchListCardAsync(
            SeedConstants.UserId,
            "movie",
            PlayableMovieId,
            null
        );

        removed.Should().Be(0);
        await using MediaContext context = await _factory.CreateDbContextAsync();
        (await context.WatchListItems.CountAsync(w => w.MovieId == PlayableMovieId))
            .Should()
            .Be(1);
    }

    private async Task<HashSet<UserData>> GetContinueWatchingAsync(Guid userId)
    {
        await using MediaContext context = await _factory.CreateDbContextAsync();
        HomeRepository repository = new(context, _factory);
        return await repository.GetContinueWatchingAsync(userId, "en", "US");
    }

    private async Task AddWatchListItemAsync(
        Guid userId,
        int? movieId = null,
        int? tvId = null
    )
    {
        await using MediaContext context = await _factory.CreateDbContextAsync();
        context.WatchListItems.Add(
            new()
            {
                UserId = userId,
                MovieId = movieId,
                TvId = tvId,
            }
        );
        await context.SaveChangesAsync();
    }

    private async Task SeedMoviesAsync()
    {
        await using MediaContext context = await _factory.CreateDbContextAsync();
        context.Users.Add(
            new()
            {
                Id = SeedConstants.OtherUserId,
                Email = "other@example.invalid",
                Name = "Other",
                Allowed = true,
            }
        );
        foreach (int id in new[] { PlayableMovieId, FilelessMovieId })
            context.Movies.Add(
                new()
                {
                    Id = id,
                    Title = $"Movie {id}",
                    TitleSort = $"movie {id}",
                    LibraryId = SeedConstants.MovieLibraryId,
                }
            );
        await context.SaveChangesAsync();

        context.VideoFiles.Add(
            new()
            {
                Id = Ulid.NewUlid(),
                Filename = "Playable.2020.1080p.mkv",
                Folder = "/media/movies/Playable (2020)",
                HostFolder = "/media/movies/Playable (2020)",
                Languages = "en",
                Quality = "1080p",
                Share = "movies",
                MovieId = PlayableMovieId,
            }
        );
        await context.SaveChangesAsync();
    }
}
