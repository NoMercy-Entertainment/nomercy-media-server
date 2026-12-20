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
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Queries.Libraries;
using NoMercy.NmSystem.Domain;
using Xunit;

namespace NoMercy.Tests.Api.Dashboard;

/// <summary>
/// Deleting a library with foreign keys on (as the server runs) must succeed while rows the
/// cascade cannot reach (a collection's images and translations) still point into it.
/// </summary>
[Trait("Category", "Unit")]
public sealed class LibraryDeleteForeignKeyTests : IDisposable
{
    private sealed class SharedConnectionFactory(SqliteConnection connection)
        : IDbContextFactory<MediaContext>
    {
        public MediaContext CreateDbContext() =>
            new(new DbContextOptionsBuilder<MediaContext>().UseSqlite(connection).Options);
    }

    private readonly SqliteConnection _connection;
    private readonly SharedConnectionFactory _factory;

    public LibraryDeleteForeignKeyTests()
    {
        _connection = new("DataSource=:memory:");
        _connection.Open();
        _factory = new(_connection);
        using MediaContext bootstrap = _factory.CreateDbContext();
        bootstrap.Database.EnsureCreated();
    }

    private void ForeignKeys(bool on)
    {
        using SqliteCommand pragma = _connection.CreateCommand();
        pragma.CommandText =
            $"PRAGMA foreign_keys = {(on switch { true => "ON", false => "OFF" })};";
        pragma.ExecuteNonQuery();
    }

    [Fact]
    public async Task Deletes_a_library_whose_collection_has_images_and_translations()
    {
        Ulid libraryId = Ulid.NewUlid();
        ForeignKeys(false);
        await using (MediaContext seed = _factory.CreateDbContext())
        {
            seed.Libraries.Add(
                new()
                {
                    Id = libraryId,
                    Title = "Test Movies",
                    Type = MediaTypes.MovieMediaType,
                }
            );
            seed.Collections.Add(
                new()
                {
                    Id = 10,
                    Title = "Test Collection",
                    LibraryId = libraryId,
                }
            );
            seed.Images.Add(
                new()
                {
                    Id = 20,
                    Type = "poster",
                    FilePath = "/test-poster.jpg",
                    CollectionId = 10,
                }
            );
            seed.Translations.Add(
                new()
                {
                    Id = 30,
                    Title = "Test",
                    CollectionId = 10,
                }
            );
            await seed.SaveChangesAsync();
        }
        ForeignKeys(true);

        await new LibraryRepository(_factory).DeleteLibraryAsync(new() { Id = libraryId });

        await using MediaContext check = _factory.CreateDbContext();
        Assert.False(await check.Libraries.AnyAsync(l => l.Id == libraryId));
        Assert.False(await check.Collections.AnyAsync(c => c.Id == 10));
        Assert.False(await check.Images.AnyAsync(i => i.Id == 20));
        Assert.False(await check.Translations.AnyAsync(t => t.Id == 30));
    }

    public void Dispose() => _connection.Dispose();
}
