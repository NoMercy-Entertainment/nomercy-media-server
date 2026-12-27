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
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Moq;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.MediaProcessing.Jobs;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.MediaProcessing.Libraries;
using NoMercy.NmSystem.Domain;

namespace NoMercy.Tests.MediaProcessing.Libraries;

/// <summary>The server scans every library once at start, not only the music ones.</summary>
[Trait("Category", "Unit")]
public sealed class LibraryStartupScanServiceTests : IDisposable
{
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<MediaContext> _options;

    public LibraryStartupScanServiceTests()
    {
        _connection = new("Data Source=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<MediaContext>().UseSqlite(_connection).Options;
        using MediaContext context = new(_options);
        context.Database.EnsureCreated();
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public async Task Every_library_type_is_queued_for_a_scan()
    {
        Library music = new()
        {
            Id = Ulid.NewUlid(),
            Title = "Music",
            Type = MediaTypes.MusicMediaType,
        };
        Library movies = new()
        {
            Id = Ulid.NewUlid(),
            Title = "Movies",
            Type = MediaTypes.MovieMediaType,
        };
        Library tv = new()
        {
            Id = Ulid.NewUlid(),
            Title = "TV Shows",
            Type = MediaTypes.TvMediaType,
        };
        Library anime = new()
        {
            Id = Ulid.NewUlid(),
            Title = "Anime",
            Type = MediaTypes.AnimeMediaType,
        };
        await using (MediaContext context = new(_options))
        {
            context.Libraries.AddRange(music, movies, tv, anime);
            await context.SaveChangesAsync();
        }

        Mock<IDbContextFactory<MediaContext>> factory = new();
        factory
            .Setup(f => f.CreateDbContextAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new(_options));
        List<LibraryScanJob> queued = await DispatchScansAsync(
            factory.Object,
            new InMemoryConfigurationStore()
        );

        queued
            .Select(job => job.LibraryId)
            .Should()
            .BeEquivalentTo([music.Id, movies.Id, tv.Id, anime.Id]);
        // Nothing stored yet (first start after the update): one full scan.
        queued.Should().OnlyContain(job => job.ChangedSince == null);
    }

    [Theory]
    [InlineData(null, 50)]
    [InlineData("30", 30)]
    public async Task DispatchScansAsync_EachLibrary_CountsFromItsOwnLastCompleteScan(
        string? marginMinutes,
        int expectedMinute
    )
    {
        Library scanned = new()
        {
            Id = Ulid.NewUlid(),
            Title = "Movies",
            Type = MediaTypes.MovieMediaType,
        };
        Library neverScanned = new()
        {
            Id = Ulid.NewUlid(),
            Title = "TV Shows",
            Type = MediaTypes.TvMediaType,
        };
        await using (MediaContext context = new(_options))
        {
            context.Libraries.AddRange(scanned, neverScanned);
            await context.SaveChangesAsync();
        }

        Mock<IDbContextFactory<MediaContext>> factory = new();
        factory
            .Setup(f => f.CreateDbContextAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new(_options));
        InMemoryConfigurationStore store = new();
        store.SetValue(
            LibraryAutoRefreshState.LastCompleteScanKeyPrefix + scanned.Id,
            "2030-01-01T12:00:00.0000000Z"
        );
        if (marginMinutes is not null)
            store.SetValue(LibraryAutoRefreshState.ScanMarginMinutesKey, marginMinutes);

        List<LibraryScanJob> queued = await DispatchScansAsync(factory.Object, store);

        queued
            .Single(job => job.LibraryId == scanned.Id)
            .ChangedSince.Should()
            .Be(new DateTime(2030, 1, 1, 11, expectedMinute, 0, DateTimeKind.Utc));
        queued.Single(job => job.LibraryId == neverScanned.Id).ChangedSince.Should().BeNull();
    }

    [Theory]
    [InlineData(null, "2030-03-01T08:00:00.0000000Z")]
    [InlineData("2030-01-01T12:00:00.0000000Z", null)]
    public async Task DispatchScansAsync_StoresTheFullScanTimeOnlyForAFullScan(
        string? lastComplete,
        string? expected
    )
    {
        Library movies = new()
        {
            Id = Ulid.NewUlid(),
            Title = "Movies",
            Type = MediaTypes.MovieMediaType,
        };
        await using (MediaContext context = new(_options))
        {
            context.Libraries.Add(movies);
            await context.SaveChangesAsync();
        }

        Mock<IDbContextFactory<MediaContext>> factory = new();
        factory
            .Setup(f => f.CreateDbContextAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new(_options));
        InMemoryConfigurationStore store = new();
        if (lastComplete is not null)
            store.SetValue(
                LibraryAutoRefreshState.LastCompleteScanKeyPrefix + movies.Id,
                lastComplete
            );

        await DispatchScansAsync(factory.Object, store);

        store
            .GetValue(LibraryAutoRefreshState.LastFullScanKeyPrefix + movies.Id)
            .Should()
            .Be(expected);
    }

    private static async Task<List<LibraryScanJob>> DispatchScansAsync(
        IDbContextFactory<MediaContext> factory,
        InMemoryConfigurationStore store
    )
    {
        List<LibraryScanJob> queued = [];
        // A startup scan is a background scan. Only the announce-free overload is set up,
        // and a strict mock fails on the others.
        Mock<JobDispatcher> dispatcher = new(MockBehavior.Strict);
        dispatcher
            .Setup(d => d.DispatchJob(It.IsAny<LibraryScanJob>()))
            .Callback<LibraryScanJob>(queued.Add);

        using LibraryStartupScanService service = new(
            new Mock<IHostApplicationLifetime>().Object,
            factory,
            dispatcher.Object,
            new LibraryAutoRefreshState(store),
            new FakeTimeProvider(new DateTimeOffset(2030, 3, 1, 8, 0, 0, TimeSpan.Zero)),
            NullLogger<LibraryStartupScanService>.Instance
        );
        await service.DispatchScansAsync(CancellationToken.None);
        return queued;
    }
}
