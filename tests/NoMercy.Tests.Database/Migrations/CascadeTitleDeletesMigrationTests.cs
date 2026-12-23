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

namespace NoMercy.Tests.Database.Migrations;

/// <summary>
/// Twelve foreign keys under a title start to cascade. Replayed the way a self-hosted
/// install sees it: the rows, indexes and triggers of the rebuilt tables stay, the keys
/// cascade, and a server rolled back gets RESTRICT again.
/// </summary>
[Trait("Category", "Integration")]
public class CascadeTitleDeletesMigrationTests : IDisposable
{
    private const string PreviousMigration = "20261222122600_RemoveUnusedTablesAndColumns";
    private const string ThisMigration = "20261222161218_CascadeTitleDeletes";

    private static readonly (string Table, string Column)[] CascadingKeys =
    [
        ("Images", "CastId"),
        ("Images", "CrewId"),
        ("Images", "CollectionId"),
        ("Roles", "GuestStarId"),
        ("Casts", "RoleId"),
        ("UserData", "SpecialItemId"),
        ("UserData", "CollectionId"),
        ("PlaybackPreferences", "CollectionId"),
        ("Translations", "CollectionId"),
        ("CollectionLibrary", "CollectionId"),
        ("CollectionMovie", "CollectionId"),
        ("CollectionUser", "CollectionId"),
    ];

    private readonly string _databasePath = Path.Combine(
        Path.GetTempPath(),
        $"nm_cascade_title_deletes_migration_{Guid.NewGuid():N}.db"
    );

    public void Dispose()
    {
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

    private static async Task<List<string>> DeleteActionsAsync(MediaContext context)
    {
        List<string> actions = [];

        foreach ((string table, string column) in CascadingKeys)
        {
            actions.Add(
                await context
                    .Database.SqlQuery<string>(
                        $"SELECT on_delete AS Value FROM pragma_foreign_key_list({table}) WHERE \"from\" = {column}"
                    )
                    .SingleAsync()
            );
        }

        return actions;
    }

    private static Task<List<string>> IndexesAndTriggersAsync(MediaContext context) =>
        context
            .Database.SqlQuery<string>(
                $"SELECT type || ' ' || name || ' ' || sql AS Value FROM sqlite_master WHERE type IN ('index', 'trigger') AND sql IS NOT NULL ORDER BY type, name"
            )
            .ToListAsync();

    private static Task<List<string>> BrokenLinksAsync(MediaContext context) =>
        context
            .Database.SqlQuery<string>($"SELECT \"table\" AS Value FROM pragma_foreign_key_check")
            .ToListAsync();

    private static async Task SeedCollectionAsync(MediaContext context, int collectionId)
    {
        Library library = new()
        {
            Id = Ulid.NewUlid(),
            Title = "Made Up Films",
            Type = "movie",
        };
        context.Libraries.Add(library);
        context.Collections.Add(
            new()
            {
                Id = collectionId,
                Title = "Made Up Saga",
                LibraryId = library.Id,
            }
        );
        context.Images.Add(
            new()
            {
                FilePath = "/saga.jpg",
                Type = "poster",
                CollectionId = collectionId,
            }
        );
        context.Translations.Add(new() { CollectionId = collectionId, Title = "Une Saga" });
        context.CollectionLibrary.Add(new(collectionId, library.Id));
        await context.SaveChangesAsync();
    }

    private async Task<MediaContext> OpenAtPreviousMigrationAsync()
    {
        MediaContext context = OpenContext();
        await context.GetService<IMigrator>().MigrateAsync(PreviousMigration);

        return context;
    }

    [Fact]
    public async Task AnUpdatedServer_HasTheTwelveKeysCascading()
    {
        await using (MediaContext oldContext = await OpenAtPreviousMigrationAsync())
        {
            (await DeleteActionsAsync(oldContext))
                .Should()
                .OnlyContain(action => action == "RESTRICT");
        }

        await using MediaContext upgradeContext = OpenContext();
        await upgradeContext.Database.MigrateAsync();

        (await DeleteActionsAsync(upgradeContext))
            .Should()
            .OnlyContain(action => action == "CASCADE");
    }

    [Fact]
    public async Task AnUpdatedServer_KeepsItsRowsIndexesAndTriggers()
    {
        List<string> before;

        await using (MediaContext oldContext = await OpenAtPreviousMigrationAsync())
        {
            await SeedCollectionAsync(oldContext, 4242);
            before = await IndexesAndTriggersAsync(oldContext);
        }

        await using (MediaContext upgradeContext = OpenContext())
        {
            await upgradeContext.GetService<IMigrator>().MigrateAsync(ThisMigration);
        }

        await using MediaContext readContext = OpenContext();

        before.Should().Contain(entry => entry.StartsWith("trigger "));
        (await IndexesAndTriggersAsync(readContext)).Should().Equal(before);
        (await readContext.Images.CountAsync(image => image.CollectionId == 4242)).Should().Be(1);
        (await readContext.Translations.CountAsync(row => row.CollectionId == 4242)).Should().Be(1);
        (await readContext.CollectionLibrary.CountAsync(row => row.CollectionId == 4242))
            .Should()
            .Be(1);
        (await BrokenLinksAsync(readContext)).Should().BeEmpty();
    }

    [Fact]
    public async Task AfterTheUpdate_DeletingACollection_TakesItsDependentRows()
    {
        await using (MediaContext oldContext = await OpenAtPreviousMigrationAsync())
        {
            await SeedCollectionAsync(oldContext, 4242);
        }

        await using MediaContext context = OpenContext();
        await context.Database.MigrateAsync();

        await context.Collections.Where(collection => collection.Id == 4242).ExecuteDeleteAsync();

        (await context.Images.CountAsync(image => image.CollectionId == 4242)).Should().Be(0);
        (await context.Translations.CountAsync(row => row.CollectionId == 4242)).Should().Be(0);
        (await context.CollectionLibrary.CountAsync(row => row.CollectionId == 4242))
            .Should()
            .Be(0);
        (await context.Libraries.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task AServerRolledBack_GetsRestrictAgain_AndKeepsItsIndexes()
    {
        List<string> before;

        await using (MediaContext oldContext = await OpenAtPreviousMigrationAsync())
        {
            before = await IndexesAndTriggersAsync(oldContext);
        }

        await using (MediaContext context = OpenContext())
        {
            await context.Database.MigrateAsync();
        }

        await using MediaContext rolledBack = OpenContext();
        await rolledBack.GetService<IMigrator>().MigrateAsync(PreviousMigration);

        (await DeleteActionsAsync(rolledBack)).Should().OnlyContain(action => action == "RESTRICT");
        (await IndexesAndTriggersAsync(rolledBack)).Should().Equal(before);
    }
}
