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
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Music;
using NoMercy.Encoder.Analysis;
using NoMercy.MediaProcessing.Jobs;
using NoMercy.MediaProcessing.Libraries;
using NoMercy.NmSystem.Domain;
using NoMercy.Storage;
using NoMercy.Storage.Drivers.Local;
using NoMercy.Storage.Validation;
using NoMercy.Tests.MediaProcessing.Files;
using NoMercy.Tests.MediaProcessing.Jobs;

namespace NoMercy.Tests.MediaProcessing.Libraries;

/// <summary>
/// Issue #710: a folder scan touches only the folder it names. A music library with two
/// folders, each holding a track row whose file is gone, shows which folder was scanned.
/// </summary>
[Trait("Category", "Unit")]
public sealed class LibraryManagerFolderScopeTests : IDisposable
{
    private readonly string _driveRoot;
    private readonly SqliteConnection _connection;
    private readonly MediaContext _context;
    private readonly IStorage _storage;
    private readonly Folder _folderA;
    private readonly Folder _folderB;
    private readonly Library _library;
    private readonly List<Ulid> _scannedFolderIds = [];

    public LibraryManagerFolderScopeTests()
    {
        _driveRoot = Path.Combine(Path.GetTempPath(), $"nm-folder-scope-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(_driveRoot, "MusicA"));
        Directory.CreateDirectory(Path.Combine(_driveRoot, "MusicB"));

        LocalStorageDriver driver = new();
        _storage = new LocalStorage(driver, new StoragePathGuard([_driveRoot], driver));

        _connection = new("Data Source=:memory:");
        _connection.Open();
        using (SqliteCommand fkOff = _connection.CreateCommand())
        {
            fkOff.CommandText = "PRAGMA foreign_keys = OFF;";
            fkOff.ExecuteNonQuery();
        }

        _context = new(new DbContextOptionsBuilder<MediaContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();

        _folderA = new()
        {
            Id = Ulid.NewUlid(),
            DriverId = Ulid.NewUlid(),
            Path = "MusicA",
        };
        _folderB = new()
        {
            Id = Ulid.NewUlid(),
            DriverId = Ulid.NewUlid(),
            Path = "MusicB",
        };
        _library = new()
        {
            Id = Ulid.NewUlid(),
            Title = "Test Music",
            Type = MediaTypes.MusicMediaType,
        };
        _context.Folders.AddRange(_folderA, _folderB);
        _context.Libraries.Add(_library);
        _context.FolderLibrary.Add(new(_folderA.Id, _library.Id));
        _context.FolderLibrary.Add(new(_folderB.Id, _library.Id));
        _context.SaveChanges();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
        if (Directory.Exists(_driveRoot))
            Directory.Delete(_driveRoot, recursive: true);
    }

    private Guid SeedLiveTrackAndStaleTrack(Folder folder, out Guid stale)
    {
        string album = Path.Combine(_driveRoot, folder.Path, "Synthetic Artist", "Album");
        Directory.CreateDirectory(album);
        string liveFile = Path.Combine(album, "01 Live.mp3");
        File.WriteAllText(liveFile, "audio");

        Guid live = SeedTrack(folder, album, "01 Live.mp3");
        stale = SeedTrack(folder, album, "05 Gone.mp3");
        return live;
    }

    private Guid SeedTrack(Folder folder, string albumFolder, string file)
    {
        string host = albumFolder.Replace('\\', '/');
        Track row = new()
        {
            Id = Guid.NewGuid(),
            Name = Path.GetFileNameWithoutExtension(file),
            FolderId = folder.Id,
            HostFolder = host,
            Filename = "/" + file,
            LibraryFolder = null!,
            Metadata = null!,
        };
        _context.Tracks.Add(row);
        _context.SaveChanges();
        return row.Id;
    }

    private LibraryManager BuildManager()
    {
        Mock<IStorageFactory> factory = new();
        factory
            .Setup(f => f.For(It.IsAny<Ulid>(), It.IsAny<Ulid>(), It.IsAny<string>()))
            .Callback<Ulid, Ulid, string>((folderId, _, _) => _scannedFolderIds.Add(folderId))
            .Returns(_storage);
        Mock<JobDispatcher> dispatcher = new();

        return new(
            new LibraryRepository(_context, new LocalStorageDriver()),
            dispatcher.Object,
            _context,
            new LocalStorageDriver(),
            factory.Object,
            new Mock<IMediaAnalyzer>().Object,
            TestFilenameParser.Default,
            NullLogger<LibraryManager>.Instance
        );
    }

    private async Task<bool> IsMarkedMissing(Guid trackId) =>
        (await _context.Tracks.AsNoTracking().SingleAsync(t => t.Id == trackId)).MissingSince
            is not null;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_folder_scan_walks_and_prunes_only_that_folder(bool newItemsOnly)
    {
        SeedLiveTrackAndStaleTrack(_folderA, out Guid staleA);
        SeedLiveTrackAndStaleTrack(_folderB, out Guid staleB);

        LibraryManager manager = BuildManager();
        if (newItemsOnly)
            await manager.ProcessNewLibraryItems(_library.Id, _folderB.Id);
        else
            await manager.ProcessLibrary(_library.Id, _folderB.Id);

        _scannedFolderIds.Distinct().Should().Equal(_folderB.Id);
        (await IsMarkedMissing(staleB)).Should().BeTrue();
        (await IsMarkedMissing(staleA)).Should().BeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_scan_without_a_folder_walks_every_folder_of_the_library(bool newItemsOnly)
    {
        SeedLiveTrackAndStaleTrack(_folderA, out Guid staleA);
        SeedLiveTrackAndStaleTrack(_folderB, out Guid staleB);

        LibraryManager manager = BuildManager();
        if (newItemsOnly)
            await manager.ProcessNewLibraryItems(_library.Id);
        else
            await manager.ProcessLibrary(_library.Id);

        _scannedFolderIds.Distinct().Should().BeEquivalentTo([_folderA.Id, _folderB.Id]);
        (await IsMarkedMissing(staleA)).Should().BeTrue();
        (await IsMarkedMissing(staleB)).Should().BeTrue();
    }

    [Fact]
    public async Task A_rescan_reports_each_finished_folder_as_a_share_of_all_folders()
    {
        RecordingJobProgress progress = new();

        await BuildManager().ProcessLibrary(_library.Id, progress: progress);

        progress.Percents.Should().BeEquivalentTo([50.0, 100.0]);
    }

    [Fact]
    public async Task A_new_items_scan_reports_each_finished_folder_as_a_share_of_all_folders()
    {
        RecordingJobProgress progress = new();

        await BuildManager().ProcessNewLibraryItems(_library.Id, progress: progress);

        progress.Percents.Should().BeEquivalentTo([50.0, 100.0]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_folder_id_outside_the_library_scans_nothing(bool newItemsOnly)
    {
        SeedLiveTrackAndStaleTrack(_folderA, out Guid staleA);
        Ulid foreignFolderId = Ulid.NewUlid();

        LibraryManager manager = BuildManager();
        if (newItemsOnly)
            await manager.ProcessNewLibraryItems(_library.Id, foreignFolderId);
        else
            await manager.ProcessLibrary(_library.Id, foreignFolderId);

        _scannedFolderIds.Should().BeEmpty();
        (await IsMarkedMissing(staleA)).Should().BeFalse();
    }
}
