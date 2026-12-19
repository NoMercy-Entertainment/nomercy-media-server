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
using Microsoft.Extensions.Logging.Abstractions;
using NoMercy.Api.DTOs.Media;
using NoMercy.Data.DTOs.Specials;
using NoMercy.Data.Repositories;
using NoMercy.Database;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Collections;
using NoMercy.Database.Queries.Movies;
using NoMercy.Database.Queries.TvShows;
using NoMercy.Tests.Repositories.Infrastructure;

namespace NoMercy.Tests.Repositories;

/// <summary>
/// The watch list is its own table: adding or removing a title writes only
/// WatchListItems and never touches the viewer's progress rows in UserData.
/// </summary>
[Trait("Category", "Characterization")]
public class WatchListTableTests : IDisposable
{
    private const int MovieId = 129;
    private const int TvId = 1399;
    private const int CollectionId = 86311;
    private static readonly Ulid SpecialId = Ulid.NewUlid();

    private readonly IDbContextFactory<MediaContext> _factory;
    private readonly SqliteConnection _connection;
    private readonly MovieQueries _movies;
    private readonly MovieEdits _movieEdits;
    private readonly TvShowQueries _tvShows;
    private readonly TvShowEdits _tvEdits;
    private readonly CollectionQueries _collections;
    private readonly CollectionEdits _collectionEdits;
    private readonly SpecialRepository _specials;
    private readonly MediaContext _specialContext;

    public WatchListTableTests()
    {
        (_factory, _connection) = TestMediaContextFactory.CreateSeededFactory();
        _movies = new(_factory);
        _movieEdits = new(_factory, NullLogger<MovieEdits>.Instance);
        _tvShows = new(_factory);
        _tvEdits = new(_factory);
        _collections = new(_factory);
        _collectionEdits = new(_factory);
        _specialContext = _factory.CreateDbContext();
        _specials = new(_specialContext, _factory);
        SeedCollectionAndSpecialAsync().GetAwaiter().GetResult();
    }

    public void Dispose()
    {
        _specialContext.Dispose();
        _connection.Dispose();
        GC.SuppressFinalize(this);
    }

    public static TheoryData<string> Kinds => ["movie", "tv", "collection", "special"];

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task Remove_KeepsTheResumeRowAtItsTime(string kind)
    {
        await SetResumeTimeAsync(kind, 1200);
        await AddToWatchListAsync(kind, add: true);

        await AddToWatchListAsync(kind, add: false);

        List<UserData> rows = await UserDataRowsAsync(kind);
        rows.Should().Contain(row => row.Time == 1200);
        rows.Should().OnlyContain(row => !row.RemovedFromContinueWatching);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task Add_WritesAWatchListItemAndNoUserData(string kind)
    {
        await DeleteUserDataAsync(kind);

        bool result = await AddToWatchListAsync(kind, add: true);

        result.Should().BeTrue();
        (await UserDataRowsAsync(kind)).Should().BeEmpty();
        (await WatchListCountAsync(kind)).Should().Be(1);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task Add_Twice_LeavesOneWatchListItem(string kind)
    {
        await AddToWatchListAsync(kind, add: true);
        await AddToWatchListAsync(kind, add: true);

        (await WatchListCountAsync(kind)).Should().Be(1);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task Remove_DeletesTheWatchListItem_OfThatUserOnly(string kind)
    {
        await AddToWatchListAsync(kind, add: true);
        await AddForOtherUserAsync(kind);

        await AddToWatchListAsync(kind, add: false);

        (await WatchListCountAsync(kind)).Should().Be(0);
        (await WatchListCountAsync(kind, SeedConstants.OtherUserId)).Should().Be(1);
    }

    [Fact]
    public async Task MovieInfoPayload_Watchlist_FollowsAddAndRemove()
    {
        (await MovieWatchlistAsync(SeedConstants.UserId)).Should().BeFalse();

        await AddToWatchListAsync("movie", add: true);
        (await MovieWatchlistAsync(SeedConstants.UserId)).Should().BeTrue();

        await AddToWatchListAsync("movie", add: false);
        (await MovieWatchlistAsync(SeedConstants.UserId)).Should().BeFalse();
    }

    [Fact]
    public async Task MovieInfoPayload_Watchlist_IsFalseForAnotherUser()
    {
        await AddToWatchListAsync("movie", add: true);
        await using (MediaContext context = await _factory.CreateDbContextAsync())
        {
            context.Users.Add(
                new()
                {
                    Id = SeedConstants.OtherUserId,
                    Email = "other@example.invalid",
                    Name = "Other",
                    Allowed = true,
                }
            );
            context.LibraryUser.Add(new(SeedConstants.MovieLibraryId, SeedConstants.OtherUserId));
            await context.SaveChangesAsync();
        }

        (await MovieWatchlistAsync(SeedConstants.OtherUserId)).Should().BeFalse();
    }

    [Fact]
    public async Task TvInfoPayload_Watchlist_FollowsAddAndRemove()
    {
        await AddToWatchListAsync("tv", add: true);
        (await TvWatchlistAsync()).Should().BeTrue();

        await AddToWatchListAsync("tv", add: false);
        (await TvWatchlistAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task SpecialInfoPayload_Watchlist_FollowsAddAndRemove()
    {
        await AddToWatchListAsync("special", add: true);
        (await SpecialWatchlistAsync()).Should().BeTrue();

        await AddToWatchListAsync("special", add: false);
        (await SpecialWatchlistAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task CollectionDetail_CarriesItsWatchListItem_ForTheUser()
    {
        await AddToWatchListAsync("collection", add: true);

        Collection? collection = await _collections.GetCollectionAsync(
            SeedConstants.UserId,
            CollectionId,
            "en",
            "US"
        );

        collection.Should().NotBeNull();
        collection!.WatchListItems.Should().ContainSingle(w => w.UserId == SeedConstants.UserId);
    }

    [Fact]
    public async Task MovieInfoPayload_Watched_IgnoresATimeZeroRow()
    {
        await using (MediaContext context = await _factory.CreateDbContextAsync())
        {
            await context
                .UserData.Where(ud => ud.VideoFileId == SeedConstants.MovieVideoFile1Id)
                .ExecuteDeleteAsync();
            context.UserData.Add(
                new()
                {
                    UserId = SeedConstants.UserId,
                    MovieId = MovieId,
                    VideoFileId = SeedConstants.MovieVideoFile1Id,
                    Type = "movie",
                    Time = 0,
                }
            );
            await context.SaveChangesAsync();
        }

        Movie? movie = await _movies.GetMovieDetailAsync(SeedConstants.UserId, MovieId, "en", "US");

        movie!
            .VideoFiles.SelectMany(file => file.UserData)
            .Select(row => row.Time)
            .Should()
            .Equal(0);
        new InfoResponseItemDto(movie, "US").Watched.Should().BeFalse();
    }

    private async Task SeedCollectionAndSpecialAsync()
    {
        await using MediaContext context = await _factory.CreateDbContextAsync();
        context.Collections.Add(
            new()
            {
                Id = CollectionId,
                Title = "Test Collection",
                TitleSort = "test collection",
                LibraryId = SeedConstants.MovieLibraryId,
            }
        );
        context.Specials.Add(new() { Id = SpecialId, Title = "Test Special" });
        await context.SaveChangesAsync();

        context.CollectionMovie.Add(new() { CollectionId = CollectionId, MovieId = MovieId });
        context.SpecialItems.Add(
            new()
            {
                SpecialId = SpecialId,
                MovieId = MovieId,
                Order = 0,
            }
        );
        context.UserData.AddRange(
            new UserData
            {
                UserId = SeedConstants.UserId,
                CollectionId = CollectionId,
                VideoFileId = SeedConstants.MovieVideoFile1Id,
                Type = "collection",
                Time = 900,
                LastPlayedDate = "2026-02-03T14:00:00Z",
            },
            new UserData
            {
                UserId = SeedConstants.UserId,
                SpecialId = SpecialId,
                VideoFileId = SeedConstants.MovieVideoFile1Id,
                Type = "specials",
                Time = 900,
                LastPlayedDate = "2026-02-03T14:00:00Z",
            }
        );
        await context.SaveChangesAsync();
    }

    private Task<bool> AddToWatchListAsync(string kind, bool add) =>
        AddToWatchListAsync(kind, add, SeedConstants.UserId);

    private Task<bool> AddToWatchListAsync(string kind, bool add, Guid userId) =>
        kind switch
        {
            "movie" => _movieEdits.AddToWatchListAsync(MovieId, userId, add),
            "tv" => _tvEdits.AddToWatchListAsync(TvId, userId, add),
            "collection" => _collectionEdits.AddToWatchListAsync(CollectionId, userId, add),
            _ => _specials.AddToWatchListAsync(SpecialId, userId, add),
        };

    private async Task AddForOtherUserAsync(string kind)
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
        await context.SaveChangesAsync();
        await AddToWatchListAsync(kind, add: true, SeedConstants.OtherUserId);
    }

    private async Task SetResumeTimeAsync(string kind, int time)
    {
        await using MediaContext context = await _factory.CreateDbContextAsync();
        IQueryable<UserData> rows = KindRows(context, kind);
        Ulid first = await rows.OrderBy(ud => ud.Id).Select(ud => ud.Id).FirstAsync();
        await context
            .UserData.Where(ud => ud.Id == first)
            .ExecuteUpdateAsync(setters => setters.SetProperty(ud => ud.Time, time));
    }

    private async Task DeleteUserDataAsync(string kind)
    {
        await using MediaContext context = await _factory.CreateDbContextAsync();
        await KindRows(context, kind).ExecuteDeleteAsync();
    }

    private async Task<List<UserData>> UserDataRowsAsync(string kind)
    {
        await using MediaContext context = await _factory.CreateDbContextAsync();
        return await KindRows(context, kind).AsNoTracking().ToListAsync();
    }

    private static IQueryable<UserData> KindRows(MediaContext context, string kind) =>
        kind switch
        {
            "movie" => context.UserData.Where(ud =>
                ud.UserId == SeedConstants.UserId && ud.MovieId == MovieId
            ),
            "tv" => context.UserData.Where(ud =>
                ud.UserId == SeedConstants.UserId && ud.TvId == TvId
            ),
            "collection" => context.UserData.Where(ud =>
                ud.UserId == SeedConstants.UserId && ud.CollectionId == CollectionId
            ),
            _ => context.UserData.Where(ud =>
                ud.UserId == SeedConstants.UserId && ud.SpecialId == SpecialId
            ),
        };

    private Task<int> WatchListCountAsync(string kind) =>
        WatchListCountAsync(kind, SeedConstants.UserId);

    private async Task<int> WatchListCountAsync(string kind, Guid userId)
    {
        await using MediaContext context = await _factory.CreateDbContextAsync();
        return await context
            .WatchListItems.Where(w => w.UserId == userId)
            .Where(w =>
                kind == "movie" ? w.MovieId == MovieId
                : kind == "tv" ? w.TvId == TvId
                : kind == "collection" ? w.CollectionId == CollectionId
                : w.SpecialId == SpecialId
            )
            .CountAsync();
    }

    private async Task<bool> MovieWatchlistAsync(Guid userId)
    {
        Movie? movie = await _movies.GetMovieDetailAsync(userId, MovieId, "en", "US");
        return new InfoResponseItemDto(movie!, "US").Watchlist;
    }

    private async Task<bool> TvWatchlistAsync()
    {
        TvDetail? detail = await _tvShows.GetTvAsync(SeedConstants.UserId, TvId, "en", "US");
        return new InfoResponseItemDto(detail!.Tv, "US").Watchlist;
    }

    private async Task<bool> SpecialWatchlistAsync()
    {
        SpecialDetailDto? detail = await _specials.GetSpecialDetailAsync(
            SeedConstants.UserId,
            SpecialId
        );
        return new SpecialResponseItemDto(detail!, []).Watchlist;
    }
}
