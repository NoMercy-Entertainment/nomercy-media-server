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

using System.Net;
using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Moq;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Movies;
using NoMercy.Encoder.Analysis;
using NoMercy.Events;
using NoMercy.Events.Media;
using NoMercy.MediaProcessing.Jobs;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.MediaProcessing.Libraries;
using NoMercy.NmSystem.Domain;
using NoMercy.Providers.Helpers;
using NoMercy.Storage;
using NoMercy.Storage.Drivers.Local;
using NoMercy.Storage.Validation;
using NoMercy.Tests.MediaProcessing.Files;

namespace NoMercy.Tests.MediaProcessing.Libraries;

/// <summary>A server start lists each library folder once; it does not visit every title.</summary>
[Trait("Category", "Unit")]
public sealed class LibraryManagerChangedTitleScanTests : IDisposable
{
    private const int KnownTitles = 25;
    private static readonly DateTime OldTime = DateTime.UtcNow.AddDays(-30);

    private readonly string _driveRoot;
    private readonly string _movieRoot;
    private readonly SqliteConnection _connection;
    private readonly MediaContext _context;
    private readonly CountingStorageDriver _counter;
    private readonly IStorageDriver _driver;
    private readonly IStorage _storage;
    private readonly Folder _folder;
    private readonly Library _library;
    private readonly InMemoryConfigurationStore _store = new();
    private readonly InMemoryEventBus _bus = new();
    private readonly List<string> _discovered = [];

    public LibraryManagerChangedTitleScanTests()
    {
        _driveRoot = Path.Combine(Path.GetTempPath(), $"nm-changed-titles-{Guid.NewGuid():N}");
        _movieRoot = Path.Combine(_driveRoot, "Movies");
        Directory.CreateDirectory(_movieRoot);

        LocalStorageDriver local = new();
        (_driver, _counter) = CountingStorageDriver.Wrap(local);
        _storage = new LocalStorage(_driver, new StoragePathGuard([_driveRoot], local));

        _connection = new("Data Source=:memory:");
        _connection.Open();
        using (SqliteCommand foreignKeysOff = _connection.CreateCommand())
        {
            foreignKeysOff.CommandText = "PRAGMA foreign_keys = OFF;";
            foreignKeysOff.ExecuteNonQuery();
        }

        _context = new(new DbContextOptionsBuilder<MediaContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();

        _folder = new()
        {
            Id = Ulid.NewUlid(),
            DriverId = Ulid.NewUlid(),
            Path = "Movies",
        };
        _library = new()
        {
            Id = Ulid.NewUlid(),
            Title = "Synthetic Movies",
            Type = MediaTypes.MovieMediaType,
        };
        _context.Folders.Add(_folder);
        _context.Libraries.Add(_library);
        _context.FolderLibrary.Add(new(_folder.Id, _library.Id));
        _context.SaveChanges();

        for (int i = 1; i <= KnownTitles; i++)
            AddKnownTitle(i);

        _bus.Subscribe<MediaDiscoveredEvent>(
            (discovered, _) =>
            {
                _discovered.Add(Path.GetFileName(discovered.FilePath));
                return Task.CompletedTask;
            }
        );
        HttpClientProvider.Initialize(new NoResultsHttpClientFactory());
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
        if (Directory.Exists(_driveRoot))
            Directory.Delete(_driveRoot, recursive: true);
    }

    private void AddTitleFolder(string name)
    {
        string path = Path.Combine(_movieRoot, name);
        Directory.CreateDirectory(path);
        Directory.SetLastWriteTimeUtc(path, OldTime);
    }

    private void AddKnownTitle(int number)
    {
        string name = $"Known Title {number} (2001)";
        AddTitleFolder(name);
        Movie movie = new()
        {
            Id = number,
            Title = name,
            Folder = "/" + name,
        };
        _context.Movies.Add(movie);
        _context.LibraryMovie.Add(new(_library.Id, movie.Id));
        _context.SaveChanges();
    }

    private Task ScanAsync(DateTime? changedSince) =>
        BuildManager().ProcessNewLibraryItems(_library.Id, changedSince: changedSince);

    private LibraryManager BuildManager()
    {
        Mock<IStorageFactory> factory = new();
        factory
            .Setup(f => f.For(It.IsAny<Ulid>(), It.IsAny<Ulid>(), It.IsAny<string>()))
            .Returns(_storage);

        return new(
            new LibraryRepository(_context, new LocalStorageDriver()),
            new Mock<JobDispatcher>().Object,
            _context,
            _driver,
            factory.Object,
            new Mock<IMediaAnalyzer>().Object,
            TestFilenameParser.Default,
            NullLogger<LibraryManager>.Instance,
            _bus
        );
    }

    [Fact]
    public async Task ProcessNewLibraryItems_ChangedSinceAndNothingNew_ListsOnlyTheLibraryFolder()
    {
        await ScanAsync(DateTime.UtcNow.AddHours(-1));

        _counter.ListedUnder(_movieRoot).Should().Equal(".");
        _counter.FolderTimeReads.Should().Be(0);
        _discovered.Should().BeEmpty();
    }

    [Fact]
    public async Task ProcessNewLibraryItems_UnknownTitleWithAnOldTime_IsFound()
    {
        AddTitleFolder("Moved Here (1999)");

        await ScanAsync(DateTime.UtcNow.AddHours(-1));

        _discovered.Should().Equal("Moved Here (1999)");
    }

    [Fact]
    public async Task ProcessNewLibraryItems_UnknownTitleInAnUnchangedLibraryFolder_IsNotTriedAgain()
    {
        AddTitleFolder("Never Matched (1999)");
        Directory.SetLastWriteTimeUtc(_movieRoot, OldTime);

        await ScanAsync(DateTime.UtcNow.AddHours(-1));

        _discovered.Should().BeEmpty();
    }

    [Fact]
    public async Task ProcessNewLibraryItems_NoChangedSince_ReadsTheTimeOfEveryTitle()
    {
        await ScanAsync(changedSince: null);

        _counter.FolderTimeReads.Should().Be(KnownTitles);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Start_LibraryOfflineAtBoot_NextStartFindsTheTitleAddedMeanwhile(
        bool listingThrows
    )
    {
        SetLastScan(DateTimeOffset.UtcNow.AddHours(-2));
        AddNewTitle("Added Meanwhile (1999)");
        string away = _movieRoot + "-away";
        if (listingThrows)
            _counter.FailingPath = _movieRoot;
        else
        {
            Directory.Move(_movieRoot, away);
            Directory.CreateDirectory(_movieRoot);
        }

        await StartServerAsync();
        _counter.FailingPath = null;
        if (!listingThrows)
        {
            Directory.Delete(_movieRoot);
            Directory.Move(away, _movieRoot);
        }
        await StartServerAsync();

        _discovered.Should().Equal("Added Meanwhile (1999)");
    }

    [Fact]
    public async Task Start_TitleAddedWhileTheServerRanUnwatched_IsFoundAtTheNextStart()
    {
        FakeTimeProvider twoHoursAgo = new(DateTimeOffset.UtcNow.AddHours(-2));
        await StartServerAsync(twoHoursAgo);
        AddNewTitle("Added While Running (1999)");

        await StartServerAsync();

        _discovered.Should().Equal("Added While Running (1999)");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Start_OneFolderOfTwoNotListed_KeepsTheOldScanTime(bool listingThrows)
    {
        string second = Path.Combine(_driveRoot, "More Movies");
        Directory.CreateDirectory(second);
        Folder folder = new()
        {
            Id = Ulid.NewUlid(),
            DriverId = Ulid.NewUlid(),
            Path = "More Movies",
        };
        _context.Folders.Add(folder);
        _context.FolderLibrary.Add(new(folder.Id, _library.Id));
        _context.SaveChanges();
        if (listingThrows)
        {
            Directory.CreateDirectory(Path.Combine(second, "Title (1999)"));
            _counter.FailingPath = second;
        }
        DateTimeOffset earlier = DateTimeOffset.UtcNow.AddHours(-2);
        SetLastScan(earlier);
        string? before = LastScan();

        await StartServerAsync();

        LastScan().Should().Be(before);
    }

    [Fact]
    public async Task ScanAsync_EveryFolderListed_StoresTheTimeTheScanStarted()
    {
        FakeTimeProvider clock = new(new DateTimeOffset(2030, 3, 1, 8, 0, 0, TimeSpan.Zero));
        _bus.Subscribe<MediaDiscoveredEvent>(
            (_, _) =>
            {
                clock.Advance(TimeSpan.FromHours(1));
                return Task.CompletedTask;
            }
        );
        AddNewTitle("New (1999)");

        await new LibraryScanJob { LibraryId = _library.Id }.ScanAsync(
            BuildManager(),
            new(_store),
            clock
        );

        LastScan().Should().Be("2030-03-01T08:00:00.0000000Z");
    }

    [Fact]
    public async Task ScanAsync_OneFolderOnly_StoresNoScanTime()
    {
        LibraryScanJob job = new() { LibraryId = _library.Id, FolderId = _folder.Id };

        await job.ScanAsync(BuildManager(), new(_store), TimeProvider.System);

        LastScan().Should().BeNull();
    }

    // A title that reached the share an hour ago.
    private void AddNewTitle(string name)
    {
        DateTime anHourAgo = DateTime.UtcNow.AddHours(-1);
        AddTitleFolder(name);
        Directory.SetLastWriteTimeUtc(Path.Combine(_movieRoot, name), anHourAgo);
        Directory.SetLastWriteTimeUtc(_movieRoot, anHourAgo);
    }

    private void SetLastScan(DateTimeOffset at) =>
        new LibraryAutoRefreshState(_store).RecordCompleteScan(_library.Id, at);

    private string? LastScan() =>
        _store.GetValue(LibraryAutoRefreshState.LastCompleteScanKeyPrefix + _library.Id);

    private async Task StartServerAsync(TimeProvider? clock = null)
    {
        foreach (LibraryScanJob job in await QueueStartupScansAsync())
        {
            // The queue logs a failed scan job; the server stays up.
            try
            {
                await job.ScanAsync(BuildManager(), new(_store), clock ?? TimeProvider.System);
            }
            catch (IOException) { }
        }
    }

    private async Task<List<LibraryScanJob>> QueueStartupScansAsync()
    {
        List<LibraryScanJob> queued = [];
        Mock<IDbContextFactory<MediaContext>> contexts = new();
        contexts
            .Setup(f => f.CreateDbContextAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() =>
                new(new DbContextOptionsBuilder<MediaContext>().UseSqlite(_connection).Options)
            );
        Mock<JobDispatcher> dispatcher = new(MockBehavior.Strict);
        dispatcher
            .Setup(d => d.DispatchJob(It.IsAny<LibraryScanJob>()))
            .Callback<LibraryScanJob>(queued.Add);

        using LibraryStartupScanService service = new(
            new Mock<IHostApplicationLifetime>().Object,
            contexts.Object,
            dispatcher.Object,
            new LibraryAutoRefreshState(_store),
            TimeProvider.System,
            NullLogger<LibraryStartupScanService>.Instance
        );
        await service.DispatchScansAsync(CancellationToken.None);
        return queued;
    }

    private sealed class NoResultsHttpClientFactory : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) =>
            new(new NoResultsHandler()) { BaseAddress = new("https://api.themoviedb.org/3/") };

        private sealed class NoResultsHandler : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request,
                CancellationToken cancellationToken
            ) =>
                Task.FromResult(
                    new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(
                            """{"page":1,"results":[],"total_pages":0,"total_results":0}""",
                            Encoding.UTF8,
                            "application/json"
                        ),
                    }
                );
        }
    }
}
