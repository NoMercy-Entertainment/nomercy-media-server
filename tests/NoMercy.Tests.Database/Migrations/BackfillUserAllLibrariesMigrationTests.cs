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
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Users;

namespace NoMercy.Tests.Database.Migrations;

/// <summary>
/// A person who already had every library gets the all-libraries flag on upgrade (nomercy-app-kmp#221).
/// </summary>
[Trait("Category", "Integration")]
public class BackfillUserAllLibrariesMigrationTests : IDisposable
{
    private const string PreviousMigration = "20261206004205_AddWatchListItems";

    private readonly string _databasePath = Path.Combine(
        Path.GetTempPath(),
        $"nm_backfill_all_libraries_{Guid.NewGuid():N}.db"
    );

    private readonly Ulid _moviesId = Ulid.NewUlid();
    private readonly Ulid _showsId = Ulid.NewUlid();

    public void Dispose()
    {
        // Pooled handles keep the file locked on Windows past Dispose().
        SqliteConnection.ClearAllPools();

        if (File.Exists(_databasePath))
        {
            File.Delete(_databasePath);
        }

        GC.SuppressFinalize(this);
    }

    [Fact]
    public async Task PersonWithEveryLibrary_GetsTheFlag()
    {
        Guid everything = Guid.NewGuid();
        await SeedAsync(withLibraries: true, (everything, [_moviesId, _showsId]));

        await UpgradeAsync();

        Assert.True(await FlagOfAsync(everything));
    }

    [Fact]
    public async Task PersonWithSomeLibraries_KeepsTheChosenList()
    {
        Guid some = Guid.NewGuid();
        await SeedAsync(withLibraries: true, (some, [_moviesId]));

        await UpgradeAsync();

        Assert.False(await FlagOfAsync(some));
    }

    [Fact]
    public async Task PersonWithNoLibraries_StaysWithout()
    {
        Guid none = Guid.NewGuid();
        await SeedAsync(withLibraries: true, (none, []));

        await UpgradeAsync();

        Assert.False(await FlagOfAsync(none));
    }

    [Fact]
    public async Task ServerWithoutLibraries_SetsNoFlag()
    {
        Guid person = Guid.NewGuid();
        await SeedAsync(withLibraries: false, (person, []));

        await UpgradeAsync();

        Assert.False(await FlagOfAsync(person));
    }

    private MediaContext OpenContext()
    {
        DbContextOptionsBuilder<MediaContext> builder = new();
        builder.UseSqlite($"Data Source={_databasePath}");

        return new(builder.Options);
    }

    private async Task SeedAsync(bool withLibraries, params (Guid Id, Ulid[] Libraries)[] people)
    {
        await using MediaContext context = OpenContext();
        await context.GetService<IMigrator>().MigrateAsync(PreviousMigration);

        if (withLibraries)
        {
            context.Add(
                new Library
                {
                    Id = _moviesId,
                    Title = "Movies",
                    Type = "movie",
                }
            );
            context.Add(
                new Library
                {
                    Id = _showsId,
                    Title = "Shows",
                    Type = "tv",
                }
            );
        }

        foreach ((Guid id, Ulid[] libraries) in people)
        {
            context.Add(
                new User
                {
                    Id = id,
                    Email = $"{id:N}@example.test",
                    Name = "Person",
                }
            );
            foreach (Ulid libraryId in libraries)
            {
                context.Add(new LibraryUser(libraryId, id));
            }
        }

        await context.SaveChangesAsync();
    }

    private async Task UpgradeAsync()
    {
        await using MediaContext upgradeContext = OpenContext();
        await upgradeContext.Database.MigrateAsync();
    }

    private async Task<bool> FlagOfAsync(Guid userId)
    {
        await using MediaContext readContext = OpenContext();
        return await readContext
            .Users.AsNoTracking()
            .Where(user => user.Id == userId)
            .Select(user => user.AllLibraries)
            .SingleAsync();
    }
}
