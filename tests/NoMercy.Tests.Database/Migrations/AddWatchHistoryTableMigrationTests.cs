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
using NoMercy.Database.Models.Users;

namespace NoMercy.Tests.Database.Migrations;

[Trait("Category", "Integration")]
public class AddWatchHistoryTableMigrationTests : IDisposable
{
    private const string PreviousMigration = "20261206031517_BackfillUserAllLibraries";
    private const string ThisMigration = "20261212203207_AddWatchHistoryTable";

    private readonly string _databasePath = Path.Combine(
        Path.GetTempPath(),
        $"nm_watch_history_migration_{Guid.NewGuid():N}.db"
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

    [Theory]
    [InlineData("movie", 5400, true)]
    [InlineData("movie", 5399, false)]
    [InlineData("tv", 5400, false)]
    [InlineData("tv", 5700, true)]
    public async Task Up_FinishedRow_BecomesOneHistoryRowByTheTitleKindCutoff(
        string type,
        int time,
        bool expected
    )
    {
        Ulid file = await SeedMovieAsync(201, "01:40:00");
        Ulid rowId = await SeedUserDataAsync(201, file, type, time);

        await MigrateToLatestAsync();

        await using MediaContext context = OpenContext();
        List<WatchHistory> rows = await context.WatchHistory.AsNoTracking().ToListAsync();
        Ulid[] expectedIds = expected switch
        {
            true => [rowId],
            false => [],
        };
        rows.Select(row => row.Id).Should().BeEquivalentTo(expectedIds);
        (await context.UserData.AsNoTracking().AnyAsync(ud => ud.Id == rowId)).Should().BeTrue();
    }

    [Fact]
    public async Task Up_FileWithoutADuration_GetsNoHistoryRow()
    {
        Ulid file = await SeedMovieAsync(202, null);
        await SeedUserDataAsync(202, file, "movie", 9999);

        await MigrateToLatestAsync();

        await using MediaContext context = OpenContext();
        (await context.WatchHistory.AsNoTracking().AnyAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task Down_DropsTheTableAndKeepsTheResumePoint()
    {
        Ulid file = await SeedMovieAsync(203, "01:40:00");
        Ulid rowId = await SeedUserDataAsync(203, file, "movie", 5500);
        await MigrateToLatestAsync();

        await using (MediaContext context = OpenContext())
        {
            await context.GetService<IMigrator>().MigrateAsync(PreviousMigration);
        }

        await using SqliteConnection connection = new($"Data Source={_databasePath}");
        await connection.OpenAsync();
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText =
            "SELECT (SELECT COUNT(*) FROM sqlite_master WHERE name = 'WatchHistory'), "
            + "(SELECT COUNT(*) FROM UserData WHERE Id = $id)";
        command.Parameters.AddWithValue("$id", rowId.ToString());
        await using SqliteDataReader reader = await command.ExecuteReaderAsync();
        (await reader.ReadAsync()).Should().BeTrue();
        reader.GetInt32(0).Should().Be(0);
        reader.GetInt32(1).Should().Be(1);
    }

    private async Task MigrateToLatestAsync()
    {
        await using MediaContext context = OpenContext();
        await context.GetService<IMigrator>().MigrateAsync(ThisMigration);
    }

    private async Task<Ulid> SeedMovieAsync(int movieId, string? duration)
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
                Duration = duration,
            }
        );
        await context.SaveChangesAsync();

        return id;
    }

    // The cutoff reads the row's Type, so a "tv" row on a movie file still tests the episode rule.
    private async Task<Ulid> SeedUserDataAsync(int movieId, Ulid videoFileId, string type, int time)
    {
        await using MediaContext context = OpenContext();
        UserData row = new()
        {
            UserId = _userId,
            MovieId = movieId,
            VideoFileId = videoFileId,
            Type = type,
            Time = time,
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
