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
using NoMercy.Database.Models.Media;

namespace NoMercy.Tests.Database.Migrations;

[Trait("Category", "Integration")]
public sealed class AddVideoFileFolderAndStreamsMigrationTests : IDisposable
{
    private const string PreviousMigration = "20261222161218_CascadeTitleDeletes";
    private const string TracksJson = """[{"file":"/sprite.webp","kind":"sprite"}]""";

    private readonly SqliteConnection _connection = new("Data Source=:memory:;Foreign Keys=True");
    private readonly Ulid _folderId = Ulid.NewUlid();
    private readonly Ulid _missingFolderId = Ulid.NewUlid();

    public AddVideoFileFolderAndStreamsMigrationTests() => _connection.Open();

    public void Dispose() => _connection.Dispose();

    private MediaContext OpenContext() =>
        new(new DbContextOptionsBuilder<MediaContext>().UseSqlite(_connection).Options);

    private async Task SeedOldServerAsync()
    {
        await using MediaContext context = OpenContext();
        await context.GetService<IMigrator>().MigrateAsync(PreviousMigration);
        string driverId = Ulid.NewUlid().ToString();
        await context.Database.ExecuteSqlAsync(
            $"INSERT INTO Drivers (Id, Name, Type, Config) VALUES ({driverId}, {"disk"}, {"local"}, {"{}"})"
        );
        await context.Database.ExecuteSqlAsync(
            $"INSERT INTO Folders (Id, DriverId, Path) VALUES ({_folderId.ToString()}, {driverId}, {"/films"})"
        );
        await SeedFileAsync(context, "/good.m3u8", _folderId.ToString());
        await SeedFileAsync(context, "/unreadable.m3u8", "films");
        await SeedFileAsync(context, "/gone.m3u8", _missingFolderId.ToString());
    }

    private static Task<int> SeedFileAsync(MediaContext context, string filename, string share) =>
        context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO VideoFiles (Id, Filename, HostFolder, Languages, Quality, Share, Track)
            VALUES ({Ulid.NewUlid().ToString()}, {filename}, {"/films/a"}, {"[]"}, {"1920"}, {share}, {TracksJson})
            """
        );

    private async Task UpgradeAsync()
    {
        await SeedOldServerAsync();
        await using MediaContext context = OpenContext();
        await context.Database.MigrateAsync();
    }

    private static Task<List<string>> TriggersAsync(MediaContext context) =>
        context
            .Database.SqlQuery<string>(
                $"SELECT name AS Value FROM sqlite_master WHERE type = 'trigger' AND tbl_name = 'VideoFiles'"
            )
            .ToListAsync();

    [Fact]
    public async Task AnUpdatedServer_FillsTheFolderOnlyWhereShareNamesOne()
    {
        await UpgradeAsync();

        await using MediaContext context = OpenContext();
        Dictionary<string, Ulid?> folders = await context
            .VideoFiles.AsNoTracking()
            .ToDictionaryAsync(file => file.Filename, file => file.FolderId);

        folders
            .Should()
            .BeEquivalentTo(
                new Dictionary<string, Ulid?>
                {
                    ["/good.m3u8"] = _folderId,
                    ["/unreadable.m3u8"] = null,
                    ["/gone.m3u8"] = null,
                }
            );
        (await TriggersAsync(context)).Should().ContainSingle();
    }

    [Fact]
    public async Task DeletingAFolder_KeepsItsVideoFiles()
    {
        await UpgradeAsync();

        await using MediaContext context = OpenContext();
        await context.Folders.Where(folder => folder.Id == _folderId).ExecuteDeleteAsync();

        VideoFile file = await context.VideoFiles.SingleAsync(row => row.Filename == "/good.m3u8");
        file.FolderId.Should().BeNull();
        file.Share.Should().Be(_folderId.ToString());
    }

    [Fact]
    public async Task DeletingAVideoFile_DeletesOnlyItsOwnStreams()
    {
        await UpgradeAsync();
        await using MediaContext context = OpenContext();
        List<VideoFile> files = await context.VideoFiles.AsNoTracking().ToListAsync();
        context.VideoFileStreams.AddRange(
            files.Select(file => new VideoFileStream { VideoFileId = file.Id, Kind = "video" })
        );
        await context.SaveChangesAsync();

        await context.VideoFiles.Where(file => file.Id == files[0].Id).ExecuteDeleteAsync();

        List<Ulid> owners = await context
            .VideoFileStreams.Select(row => row.VideoFileId)
            .ToListAsync();
        owners.Should().BeEquivalentTo([files[1].Id, files[2].Id]);
    }

    [Fact]
    public async Task AServerRolledBack_KeepsTheOldJsonAndTheTrigger()
    {
        await UpgradeAsync();

        await using MediaContext context = OpenContext();
        await context.GetService<IMigrator>().MigrateAsync(PreviousMigration);

        List<string> tracks = await context
            .Database.SqlQuery<string>($"SELECT Track AS Value FROM VideoFiles")
            .ToListAsync();
        List<string> columns = await context
            .Database.SqlQuery<string>($"SELECT name AS Value FROM pragma_table_info('VideoFiles')")
            .ToListAsync();
        tracks.Should().Equal(TracksJson, TracksJson, TracksJson);
        columns.Should().NotContain("FolderId");
        (await TriggersAsync(context)).Should().ContainSingle();
    }
}
