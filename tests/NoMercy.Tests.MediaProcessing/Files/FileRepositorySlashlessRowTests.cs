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
using Moq;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.MediaProcessing.Files;
using NoMercy.Storage;

namespace NoMercy.Tests.MediaProcessing.Files;

[Trait("Category", "Unit")]
public sealed class FileRepositorySlashlessRowTests
{
    [Fact]
    public async Task StoreVideoFile_SlashlessRowExists_AdoptsItAndKeepsItsId()
    {
        await using SqliteConnection connection = new("Data Source=:memory:");
        await connection.OpenAsync();
        await using SqliteCommand foreignKeys = connection.CreateCommand();
        foreignKeys.CommandText = "PRAGMA foreign_keys = OFF;";
        await foreignKeys.ExecuteNonQueryAsync();
        DbContextOptions<MediaContext> options = new DbContextOptionsBuilder<MediaContext>()
            .UseSqlite(connection)
            .Options;
        await using MediaContext context = new(options);
        await context.Database.EnsureCreatedAsync();
        VideoFile older = Row("srv/media/Films/A");
        context.VideoFiles.Add(older);
        await context.SaveChangesAsync();
        context.ChangeTracker.Clear();

        await new FileRepository(context, Mock.Of<IStorageDriver>()).StoreVideoFile(
            Row("/srv/media/Films/A")
        );

        VideoFile stored = await context.VideoFiles.AsNoTracking().SingleAsync();
        (stored.Id, stored.HostFolder).Should().Be((older.Id, "/srv/media/Films/A"));
    }

    private static VideoFile Row(string hostFolder) =>
        new()
        {
            Id = Ulid.NewUlid(),
            MovieId = 4242,
            Share = "films",
            Folder = "/A",
            HostFolder = hostFolder,
            Filename = "/a.mkv",
            Quality = "1080",
            Languages = "[]",
        };
}
