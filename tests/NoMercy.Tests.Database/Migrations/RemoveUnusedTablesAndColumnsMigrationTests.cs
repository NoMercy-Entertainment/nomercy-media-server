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

using System.Data;
using System.Data.Common;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NoMercy.Database;

namespace NoMercy.Tests.Database.Migrations;

/// <summary>
/// Six unused tables and two unused columns leave the schema. Replayed the way a
/// self-hosted install sees it: rows that matter stay, a table that holds rows stops
/// the migration, and a server rolled back gets the empty tables and columns back.
/// </summary>
[Trait("Category", "Integration")]
public class RemoveUnusedTablesAndColumnsMigrationTests : IDisposable
{
    private const string PreviousMigration = "20261222072050_RemoveRedundantPrefixIndexes";
    private const string ThisMigration = "20261222122600_RemoveUnusedTablesAndColumns";

    private static readonly string[] RemovedTables =
    [
        "MediaStreams",
        "MediaAttachments",
        "Messages",
        "Notifications",
        "RunningTasks",
        "NotificationUser",
    ];

    private readonly string _databasePath = Path.Combine(
        Path.GetTempPath(),
        $"nm_remove_unused_tables_migration_{Guid.NewGuid():N}.db"
    );

    public void Dispose()
    {
        // Pooled handles keep the file locked on Windows past Dispose().
        SqliteConnection.ClearAllPools();

        if (File.Exists(_databasePath))
            File.Delete(_databasePath);

        GC.SuppressFinalize(this);
    }

    private MediaContext OpenContext()
    {
        DbContextOptionsBuilder<MediaContext> builder = new();
        builder.UseSqlite($"Data Source={_databasePath}");

        return new(builder.Options);
    }

    private static Task<List<string>> NamesAsync(MediaContext context, string type, string table) =>
        context
            .Database.SqlQuery<string>(
                $"SELECT name AS Value FROM sqlite_master WHERE type = {type} AND tbl_name = {table} AND name NOT LIKE 'sqlite_autoindex%' ORDER BY name"
            )
            .ToListAsync();

    private static Task<List<string>> TableNamesAsync(MediaContext context) =>
        context
            .Database.SqlQuery<string>(
                $"SELECT name AS Value FROM sqlite_master WHERE type = 'table'"
            )
            .ToListAsync();

    private static Task<List<string>> ColumnNamesAsync(MediaContext context, string table) =>
        context
            .Database.SqlQuery<string>($"SELECT name AS Value FROM pragma_table_info({table})")
            .ToListAsync();

    private static async Task<long> RowCountAsync(MediaContext context, string table)
    {
        DbConnection connection = context.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
            await connection.OpenAsync();

        await using DbCommand command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM \"{table}\"";

        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }

    private static async Task SeedVideoFileAsync(MediaContext context, Ulid videoFileId)
    {
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO VideoFiles (Id, Chapters, Filename, HostFolder, Languages, Quality, Share, Track)
            VALUES ({videoFileId.ToString()}, {""}, {"/a.m3u8"}, {"host/a"}, {"[]"}, {"1920"}, {"share"}, {"[]"})
            """
        );
    }

    [Fact]
    public async Task AFreshInstall_HasNoneOfTheSixTablesAndNeitherColumn()
    {
        await using MediaContext context = OpenContext();
        await context.Database.MigrateAsync();

        (await TableNamesAsync(context)).Should().NotIntersectWith(RemovedTables);
        (await ColumnNamesAsync(context, "VideoFiles")).Should().NotContain("Chapters");
        (await ColumnNamesAsync(context, "Medias")).Should().NotContain("VideoFileId");
    }

    [Fact]
    public async Task AnUpdatedServer_KeepsItsFilesMediasTriggersAndIndexes()
    {
        Ulid videoFileId = Ulid.NewUlid();
        Ulid mediaId = Ulid.NewUlid();
        List<string> fileIndexesBefore;
        List<string> mediaIndexesBefore;
        List<string> fileTriggersBefore;

        await using (MediaContext oldContext = OpenContext())
        {
            await oldContext.GetService<IMigrator>().MigrateAsync(PreviousMigration);
            await SeedVideoFileAsync(oldContext, videoFileId);
            await oldContext.Database.ExecuteSqlAsync(
                $"INSERT INTO Medias (Id, Src, Size) VALUES ({mediaId.ToString()}, {"/clip.mp4"}, {10})"
            );

            fileIndexesBefore = await NamesAsync(oldContext, "index", "VideoFiles");
            mediaIndexesBefore = await NamesAsync(oldContext, "index", "Medias");
            fileTriggersBefore = await NamesAsync(oldContext, "trigger", "VideoFiles");
        }

        await using (MediaContext upgradeContext = OpenContext())
        {
            await upgradeContext.GetService<IMigrator>().MigrateAsync(ThisMigration);
        }

        await using MediaContext readContext = OpenContext();

        fileTriggersBefore.Should().NotBeEmpty();
        (await NamesAsync(readContext, "trigger", "VideoFiles")).Should().Equal(fileTriggersBefore);
        (await NamesAsync(readContext, "index", "VideoFiles")).Should().Equal(fileIndexesBefore);
        (await NamesAsync(readContext, "index", "Medias"))
            .Should()
            .Equal(mediaIndexesBefore.Where(name => name != "IX_Medias_VideoFileId_Src"));

        List<string> fileIds = await readContext
            .Database.SqlQuery<string>($"SELECT Id AS Value FROM VideoFiles")
            .ToListAsync();
        fileIds.Should().Equal(videoFileId.ToString());

        List<string> mediaSources = await readContext
            .Database.SqlQuery<string>($"SELECT Src AS Value FROM Medias")
            .ToListAsync();
        mediaSources.Should().Equal("/clip.mp4");

        List<string> brokenLinks = await readContext
            .Database.SqlQuery<string>($"SELECT \"table\" AS Value FROM pragma_foreign_key_check")
            .ToListAsync();
        brokenLinks.Should().BeEmpty();
    }

    [Fact]
    public async Task AServerWhoseDeadTablesAreAlreadyGone_StillUpdates()
    {
        await using (MediaContext oldContext = OpenContext())
        {
            await oldContext.GetService<IMigrator>().MigrateAsync(PreviousMigration);
            await oldContext.Database.ExecuteSqlRawAsync(
                "DROP TABLE NotificationUser; DROP TABLE Notifications; DROP TABLE RunningTasks;"
            );
        }

        await using MediaContext upgradeContext = OpenContext();
        await upgradeContext.Database.MigrateAsync();

        (await TableNamesAsync(upgradeContext)).Should().NotIntersectWith(RemovedTables);
    }

    [Theory]
    [InlineData("Notifications", "INSERT INTO Notifications (Id) VALUES ('a')")]
    [InlineData("Messages", "INSERT INTO Messages (Id) VALUES ('a')")]
    [InlineData("MediaStreams", "INSERT INTO MediaStreams (Id) VALUES ('a')")]
    public async Task ADeadTableThatHoldsARow_StopsTheMigration_AndKeepsTheRow(
        string table,
        string insertRow
    )
    {
        await using (MediaContext oldContext = OpenContext())
        {
            await oldContext.GetService<IMigrator>().MigrateAsync(PreviousMigration);
            await oldContext.Database.ExecuteSqlRawAsync(insertRow);
        }

        await using MediaContext upgradeContext = OpenContext();
        Func<Task> migrate = () => upgradeContext.Database.MigrateAsync();

        await migrate
            .Should()
            .ThrowAsync<SqliteException>()
            .WithMessage($"*{table} still holds rows*");

        (await TableNamesAsync(upgradeContext)).Should().Contain(RemovedTables);
        (await RowCountAsync(upgradeContext, table)).Should().Be(1);
    }

    [Fact]
    public async Task AMediaThatLinksAVideoFile_StopsTheMigration_AndKeepsTheLink()
    {
        Ulid videoFileId = Ulid.NewUlid();

        await using (MediaContext oldContext = OpenContext())
        {
            await oldContext.GetService<IMigrator>().MigrateAsync(PreviousMigration);
            await SeedVideoFileAsync(oldContext, videoFileId);
            await oldContext.Database.ExecuteSqlAsync(
                $"INSERT INTO Medias (Id, Src, Size, VideoFileId) VALUES ({Ulid.NewUlid().ToString()}, {"/clip.mp4"}, {10}, {videoFileId.ToString()})"
            );
        }

        await using MediaContext upgradeContext = OpenContext();
        Func<Task> migrate = () => upgradeContext.Database.MigrateAsync();

        await migrate
            .Should()
            .ThrowAsync<SqliteException>()
            .WithMessage("*Medias.VideoFileId still holds rows*");

        (await ColumnNamesAsync(upgradeContext, "Medias")).Should().Contain("VideoFileId");
    }

    [Fact]
    public async Task AServerRolledBack_GetsTheTablesAndColumnsBackEmpty()
    {
        await using (MediaContext context = OpenContext())
        {
            await context.Database.MigrateAsync();
        }

        await using MediaContext oldContext = OpenContext();
        await oldContext.GetService<IMigrator>().MigrateAsync(PreviousMigration);

        (await TableNamesAsync(oldContext)).Should().Contain(RemovedTables);
        (await ColumnNamesAsync(oldContext, "VideoFiles")).Should().Contain("Chapters");
        (await ColumnNamesAsync(oldContext, "Medias")).Should().Contain("VideoFileId");

        foreach (string table in RemovedTables)
        {
            (await RowCountAsync(oldContext, table)).Should().Be(0, $"{table} comes back empty");
        }

        (await NamesAsync(oldContext, "index", "Medias"))
            .Should()
            .Contain("IX_Medias_VideoFileId_Src");
        (await NamesAsync(oldContext, "trigger", "VideoFiles"))
            .Should()
            .Contain("delete_orphan_metadata_after_videofile_delete");
    }
}
