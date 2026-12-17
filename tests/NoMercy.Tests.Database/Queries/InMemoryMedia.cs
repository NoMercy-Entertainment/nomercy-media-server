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

using System.Collections.Concurrent;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NoMercy.Database;
using NoMercy.Database.Models.Storage;

namespace NoMercy.Tests.Database.Queries;

/// <summary>A real in-memory SQLite media database that hands a new context to every query class call.</summary>
public sealed class InMemoryMedia : IDbContextFactory<MediaContext>, IDisposable
{
    private static readonly ConcurrentBag<InMemoryMedia> Rooted = [];

    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<MediaContext> _options;

    public InMemoryMedia(params object[] rows)
    {
        _connection = new("DataSource=:memory:;Foreign Keys=False");
        _connection.Open();
        _options = new DbContextOptionsBuilder<MediaContext>().UseSqlite(_connection).Options;
        using MediaContext context = new(_options);
        context.Database.EnsureCreated();
        context.AddRange(rows);
        context.SaveChanges();
    }

    /// <summary>Makes every context open late, so a reader that is not guarded plans from a stale table.</summary>
    public TimeSpan OpenDelay { get; set; } = TimeSpan.Zero;

    /// <summary>Holds the system local driver and lives until the test process ends, for tests that build a controller in a static method.</summary>
    public static InMemoryMedia WithLocalDriver()
    {
        InMemoryMedia media = new(
            new Driver
            {
                Id = Driver.SystemLocalDriverId,
                Name = "System Local",
                Type = "local",
            }
        );
        Rooted.Add(media);
        return media;
    }

    public MediaContext CreateDbContext() => new(_options);

    public async Task<MediaContext> CreateDbContextAsync(
        CancellationToken cancellationToken = default
    )
    {
        if (OpenDelay > TimeSpan.Zero)
            await Task.Delay(OpenDelay, cancellationToken);

        return CreateDbContext();
    }

    /// <summary>Adds rows through one context and saves them.</summary>
    public void Seed(Action<MediaContext> add)
    {
        using MediaContext context = CreateDbContext();
        add(context);
        context.SaveChanges();
    }

    public void Dispose() => _connection.Dispose();
}
