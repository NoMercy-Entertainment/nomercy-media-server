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
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.Users;

namespace NoMercy.Tests.Database.Migrations;

[Trait("Category", "Integration")]
public class AddWatchListItemsMigrationTests : IDisposable
{
    private const string PreviousMigration = "20261205204654_AddUserAllLibraries";
    private const string ThisMigration = "20261206004205_AddWatchListItems";

    private readonly string _databasePath = Path.Combine(
        Path.GetTempPath(),
        $"nm_watchlist_items_migration_{Guid.NewGuid():N}.db"
    );

    private readonly Guid _userId = Guid.NewGuid();
    private readonly Ulid _libraryId = Ulid.NewUlid();

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();

        if (File.Exists(_databasePath))
            File.Delete(_databasePath);

        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task Up_TimeZeroRow_BecomesAWatchListItemAndTheRowIsGone()
    {
        Ulid file = await SeedMovieAsync(101);
        Ulid rowId = await SeedUserDataAsync(101, file, time: 0);

        await MigrateToLatestAsync();

        await using MediaContext context = OpenContext();
        List<WatchListItem> items = await context.WatchListItems.AsNoTracking().ToListAsync();
        items.Should().ContainSingle();
        items[0].UserId.Should().Be(_userId);
        items[0].MovieId.Should().Be(101);
        (await context.UserData.AsNoTracking().AnyAsync(ud => ud.Id == rowId)).Should().BeFalse();
    }

    [Fact]
    public async Task Up_TimeZeroRowWithAudioChoice_StaysAsUserData()
    {
        Ulid file = await SeedMovieAsync(102);
        Ulid rowId = await SeedUserDataAsync(102, file, time: 0, audio: "jpn");

        await MigrateToLatestAsync();

        await using MediaContext context = OpenContext();
        UserData kept = await context.UserData.AsNoTracking().SingleAsync(ud => ud.Id == rowId);
        kept.Audio.Should().Be("jpn");
        kept.Time.Should().Be(0);
    }

    [Fact]
    public async Task Up_TitleWithRealProgress_GetsNoWatchListItem_AndKeepsItsProgressRow()
    {
        Ulid progressFile = await SeedMovieAsync(103);
        Ulid otherFile = await AddVideoFileAsync(103);
        Ulid progressRow = await SeedUserDataAsync(103, progressFile, time: 1200);
        await SeedUserDataAsync(103, otherFile, time: 0);

        await MigrateToLatestAsync();

        await using MediaContext context = OpenContext();
        (await context.WatchListItems.AsNoTracking().AnyAsync(w => w.MovieId == 103))
            .Should()
            .BeFalse();
        UserData kept = await context.UserData.AsNoTracking().SingleAsync(ud => ud.MovieId == 103);
        kept.Id.Should().Be(progressRow);
        kept.Time.Should().Be(1200);
    }

    [Fact]
    public async Task Down_WatchListItem_BecomesATimeZeroRowAgain()
    {
        Ulid file = await SeedMovieAsync(104);
        await SeedUserDataAsync(104, file, time: 0);
        await MigrateToLatestAsync();

        await using (MediaContext context = OpenContext())
        {
            await context.GetService<IMigrator>().MigrateAsync(PreviousMigration);
        }

        await using SqliteConnection connection = new($"Data Source={_databasePath}");
        await connection.OpenAsync();
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT VideoFileId, Time FROM UserData WHERE MovieId = 104";
        await using SqliteDataReader reader = await command.ExecuteReaderAsync();
        (await reader.ReadAsync()).Should().BeTrue();
        reader.GetString(0).Should().Be(file.ToString());
        reader.GetInt32(1).Should().Be(0);
    }

    private async Task MigrateToLatestAsync()
    {
        await using MediaContext context = OpenContext();
        await context.GetService<IMigrator>().MigrateAsync(ThisMigration);
    }

    private async Task<Ulid> SeedMovieAsync(int movieId)
    {
        await using MediaContext context = await BeforeVideoFileFolderContext.OpenAtAsync(
            _databasePath,
            PreviousMigration
        );

        if (!await context.Users.AnyAsync(u => u.Id == _userId))
        {
            context.Users.Add(
                new()
                {
                    Id = _userId,
                    Email = $"{_userId:N}@example.invalid",
                    Name = "Migration Test User",
                }
            );
            context.Libraries.Add(
                new()
                {
                    Id = _libraryId,
                    Title = "Movies",
                    Type = "movie",
                    Order = 1,
                }
            );
        }

        context.Movies.Add(
            new()
            {
                Id = movieId,
                Title = $"Movie {movieId}",
                TitleSort = $"movie {movieId}",
                LibraryId = _libraryId,
            }
        );
        await context.SaveChangesAsync();

        return await AddVideoFileAsync(movieId);
    }

    private async Task<Ulid> AddVideoFileAsync(int movieId)
    {
        await using MediaContext context = await BeforeVideoFileFolderContext.OpenAtAsync(
            _databasePath,
            PreviousMigration
        );
        Ulid id = Ulid.NewUlid();
        context.VideoFiles.Add(
            new()
            {
                Id = id,
                Filename = $"movie.{id}.mkv",
                Folder = "/media/movies/example",
                HostFolder = "/media/movies/example",
                Languages = "en",
                Quality = "1080p",
                Share = "movies",
                MovieId = movieId,
            }
        );
        await context.SaveChangesAsync();

        return id;
    }

    private async Task<Ulid> SeedUserDataAsync(
        int movieId,
        Ulid videoFileId,
        int time,
        string? audio = null
    )
    {
        await using MediaContext context = OpenContext();
        UserData row = new()
        {
            UserId = _userId,
            MovieId = movieId,
            VideoFileId = videoFileId,
            Type = "movie",
            Time = time,
            Audio = audio,
            LastPlayedDate = "2026-02-01T10:00:00Z",
        };
        context.UserData.Add(row);
        await context.SaveChangesAsync();

        return row.Id;
    }

    private MediaContext OpenContext()
    {
        DbContextOptionsBuilder<MediaContext> builder = new();
        builder.UseSqlite($"Data Source={_databasePath}");

        return new(builder.Options);
    }
}
