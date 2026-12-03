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
using NoMercy.MediaProcessing.Libraries;

namespace NoMercy.Tests.MediaProcessing.Libraries;

public class ConfigurationLibraryProfileMemoryTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<AppDbContext> _options;

    public ConfigurationLibraryProfileMemoryTests()
    {
        _connection = new("DataSource=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;
        using AppDbContext db = new(_options);
        db.Database.EnsureCreated();
    }

    public void Dispose() => _connection.Dispose();

    private sealed class Factory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);
    }

    [Fact]
    public async Task RememberAsync_ThenRecalledAsync_ReturnsTheIdsInOrder()
    {
        ConfigurationLibraryProfileMemory memory = new(new Factory(_options));
        Ulid first = Ulid.NewUlid();
        Ulid second = Ulid.NewUlid();

        await memory.RememberAsync("movie", [first, second], default);

        (await memory.RecalledAsync("movie", default)).Should().Equal(first, second);
    }

    [Fact]
    public async Task RememberAsync_SecondCall_ReplacesTheFirstChoice()
    {
        ConfigurationLibraryProfileMemory memory = new(new Factory(_options));
        Ulid replaced = Ulid.NewUlid();
        Ulid kept = Ulid.NewUlid();

        await memory.RememberAsync("tv", [replaced], default);
        await memory.RememberAsync("tv", [kept], default);

        (await memory.RecalledAsync("tv", default)).Should().Equal(kept);
    }

    [Fact]
    public async Task RecalledAsync_NothingStored_ReturnsEmpty()
    {
        ConfigurationLibraryProfileMemory memory = new(new Factory(_options));

        (await memory.RecalledAsync("music", default)).Should().BeEmpty();
    }

    [Fact]
    public async Task RecalledAsync_CorruptStoredValue_ReturnsEmpty()
    {
        await using (AppDbContext db = new(_options))
            await db.SetValueAsync("library_profile_choice.movie", "not-a-ulid,,x");
        ConfigurationLibraryProfileMemory memory = new(new Factory(_options));

        (await memory.RecalledAsync("movie", default)).Should().BeEmpty();
    }
}
