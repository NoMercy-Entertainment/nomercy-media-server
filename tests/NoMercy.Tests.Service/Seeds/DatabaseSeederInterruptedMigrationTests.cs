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

using System.Reflection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NoMercy.Database;
using NoMercy.Service.Hosting;
using NoMercy.Service.Seeds;
using NoMercy.Storage.Drivers.Local;

namespace NoMercy.Tests.Service.Seeds;

public sealed class DatabaseSeederInterruptedMigrationTests
{
    private const string LastStampedMigration = "20260709132315_AddPlaylistItem";

    // A full migration run took over 20 s on the CI runner; the wait ends as soon as it finishes.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan ShortWait = TimeSpan.FromSeconds(3);

    [Fact]
    public async Task Migrate_LockLeftByAKilledFirstStart_StillApplies()
    {
        using TempFolder folder = new();
        using ServerInstanceLock instanceLock = AcquireInstanceLock(folder.Path);
        await using MediaContext context = CreateInterruptedContext(folder.Path);

        Task migrate = StartMigrate(context);

        Task finished = await Task.WhenAny(migrate, Task.Delay(Patience));
        Assert.Same(migrate, finished);
        await migrate;
        Assert.Empty(context.Database.GetPendingMigrations());
    }

    [Fact]
    public async Task Migrate_LockHeldWithoutInstanceLock_KeepsWaitingForTheOtherMigrator()
    {
        using TempFolder folder = new();
        await using MediaContext context = CreateInterruptedContext(folder.Path);

        Task migrate = StartMigrate(context);

        Task finished = await Task.WhenAny(migrate, Task.Delay(ShortWait));
        Assert.NotSame(migrate, finished);

        // The other migrator finishes: release its lock so the waiter can end.
        using SqliteConnection other = new($"Data Source={folder.Path}/media.db;Pooling=False");
        other.Open();
        using SqliteCommand release = other.CreateCommand();
        release.CommandText = "DELETE FROM \"__EFMigrationsLock\"";
        release.ExecuteNonQuery();
        await migrate.WaitAsync(Patience);
    }

    private static ServerInstanceLock AcquireInstanceLock(string folder)
    {
        ServerInstanceLockAttempt attempt = ServerInstanceLock.TryAcquire(
            new LocalStorageDriver(),
            Path.Combine(folder, "data")
        );
        return attempt.Lock ?? throw new InvalidOperationException(attempt.Problem);
    }

    private static MediaContext CreateInterruptedContext(string folder)
    {
        DbContextOptionsBuilder<MediaContext> builder = new();
        builder.UseSqlite($"Data Source={folder}/media.db;Pooling=False");
        MediaContext context = new(builder.Options);
        context.GetService<IMigrator>().Migrate(LastStampedMigration);
        context.Database.ExecuteSqlRaw(
            "CREATE TABLE IF NOT EXISTS \"__EFMigrationsLock\" (\"Id\" INTEGER NOT NULL CONSTRAINT \"PK___EFMigrationsLock\" PRIMARY KEY, \"Timestamp\" TEXT NOT NULL)"
        );
        context.Database.ExecuteSqlRaw(
            "INSERT INTO \"__EFMigrationsLock\" (\"Id\", \"Timestamp\") VALUES (1, '2026-01-01 00:00:00')"
        );
        return context;
    }

    private static Task StartMigrate(MediaContext context)
    {
        MethodInfo method = typeof(DatabaseSeeder).GetMethod(
            "Migrate",
            BindingFlags.NonPublic | BindingFlags.Static
        )!;
        bool holdsInstanceLock = ServerInstanceLock.IsHeldByThisProcess;
        return Task.Run(() => (Task)method.Invoke(null, [context, null, holdsInstanceLock])!);
    }

    private sealed class TempFolder : IDisposable
    {
        public string Path { get; } =
            System.IO.Path.Combine(AppContext.BaseDirectory, $"interrupted-{Guid.NewGuid():N}");

        public TempFolder() => Directory.CreateDirectory(Path);

        public void Dispose()
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(Path))
                Directory.Delete(Path, recursive: true);
        }
    }
}
