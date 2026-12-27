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
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.MediaProcessing.Libraries;
using NoMercy.NmSystem.Domain;
using NoMercy.Storage;
using NoMercy.Storage.Drivers.Local;
using NoMercy.Storage.Validation;
using NoMercy.Tests.MediaProcessing.Files;
using NoMercyQueue.Core.Interfaces;

namespace NoMercy.Tests.MediaProcessing.Libraries;

/// <summary>
/// The nightly "new items" music scan reported every artist folder of an already imported
/// library as new: it compared the artist folder name against the last segment of
/// Album.Folder. A music folder is new only when it holds an album folder the library
/// does not have, compared by its path under the library root.
/// </summary>
[Trait("Category", "Unit")]
public sealed class LibraryManagerNewAudioScanTests : IDisposable
{
    private readonly string _driveRoot;
    private readonly string _musicRoot;
    private readonly SqliteConnection _connection;
    private readonly MediaContext _context;
    private readonly IStorage _storage;
    private readonly CountingStorageDriver _counter;
    private readonly Folder _folder;
    private readonly Library _library;
    private readonly List<string> _dispatchedInputFolders = [];

    public LibraryManagerNewAudioScanTests()
    {
        _driveRoot = Path.Combine(Path.GetTempPath(), $"nm-new-audio-scan-{Guid.NewGuid():N}");
        _musicRoot = Path.Combine(_driveRoot, "Music");
        Directory.CreateDirectory(_musicRoot);

        LocalStorageDriver local = new();
        (IStorageDriver driver, _counter) = CountingStorageDriver.Wrap(local);
        _storage = new LocalStorage(driver, new StoragePathGuard([_driveRoot], local));

        _connection = new("Data Source=:memory:");
        _connection.Open();
        using (SqliteCommand fkOff = _connection.CreateCommand())
        {
            fkOff.CommandText = "PRAGMA foreign_keys = OFF;";
            fkOff.ExecuteNonQuery();
        }

        _context = new(new DbContextOptionsBuilder<MediaContext>().UseSqlite(_connection).Options);
        _context.Database.EnsureCreated();

        _folder = new()
        {
            Id = Ulid.NewUlid(),
            DriverId = Ulid.NewUlid(),
            Path = "Music",
        };
        _library = new()
        {
            Id = Ulid.NewUlid(),
            Title = "Synthetic Music",
            Type = MediaTypes.MusicMediaType,
        };
        _context.Folders.Add(_folder);
        _context.Libraries.Add(_library);
        _context.FolderLibrary.Add(new(_folder.Id, _library.Id));
        _context.SaveChanges();
    }

    public void Dispose()
    {
        _context.Dispose();
        _connection.Dispose();
        if (Directory.Exists(_driveRoot))
            Directory.Delete(_driveRoot, recursive: true);
    }

    // Lays out <root>/<Letter>/<Artist>/<[Year] Album> on disk and, when imported, the
    // Album row ReleaseManager would have stored for it ("/Letter/Artist/[Year] Album").
    private void AddAlbum(
        string letter,
        string artist,
        string album,
        bool imported,
        bool withAudio = true
    )
    {
        string albumFolder = Path.Combine(_musicRoot, letter, artist, album);
        Directory.CreateDirectory(albumFolder);
        if (withAudio)
            File.WriteAllText(Path.Combine(albumFolder, "01 Track.mp3"), "audio");
        if (!imported)
            return;

        string relative = $"/{letter}/{artist}/{album}";
        Album row = new()
        {
            Id = Guid.NewGuid(),
            Name = album,
            Folder = relative,
            HostFolder = relative,
            LibraryId = _library.Id,
            Library = _library,
            FolderId = _folder.Id,
            LibraryFolder = _folder,
        };
        _context.Albums.Add(row);
        _context.AlbumLibrary.Add(new(row.Id, _library.Id));
        _context.SaveChanges();
    }

    private LibraryManager BuildManager()
    {
        Mock<IStorageFactory> factory = new();
        factory
            .Setup(f => f.For(It.IsAny<Ulid>(), It.IsAny<Ulid>(), It.IsAny<string>()))
            .Returns(_storage);
        Mock<JobDispatcher> dispatcher = new();
        dispatcher
            .Setup(d => d.DispatchTracked(It.IsAny<IShouldQueue>()))
            .Callback<IShouldQueue>(job =>
            {
                lock (_dispatchedInputFolders)
                    _dispatchedInputFolders.Add(((ReleaseImportJob)job).InputFolder);
            })
            .Returns("job");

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

    private List<string> DispatchedRelativeFolders() =>
        _dispatchedInputFolders
            .Select(p => Path.GetRelativePath(_musicRoot, p).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .ToList();

    [Fact]
    public async Task ProcessNewLibraryItems_EveryAlbumOfTheLetterArtistAlbumTreeImported_DispatchesNothing()
    {
        AddAlbum("A", "Artist One", "[2001] First Album", imported: true);
        AddAlbum("A", "Artist One", "[2003] Second Album", imported: true);
        AddAlbum("A", "Artist Two", "[1999] Only Album", imported: true);
        AddAlbum("B", "Artist Three", "[2010] Other Album", imported: true);

        await BuildManager().ProcessNewLibraryItems(_library.Id);

        DispatchedRelativeFolders().Should().BeEmpty();
    }

    [Fact]
    public async Task ProcessNewLibraryItems_OneNewAlbumUnderAKnownArtist_DispatchesOnlyThatArtistFolder()
    {
        AddAlbum("A", "Artist One", "[2001] First Album", imported: true);
        AddAlbum("A", "Artist One", "[2005] New Album", imported: false);
        AddAlbum("A", "Artist Two", "[1999] Only Album", imported: true);
        AddAlbum("B", "Artist Three", "[2010] Other Album", imported: true);

        await BuildManager().ProcessNewLibraryItems(_library.Id);

        DispatchedRelativeFolders().Should().Equal("A/Artist One");
    }

    [Fact]
    public async Task ProcessNewLibraryItems_EmptyLegacyFolderLeftByARelocatedAlbum_DispatchesNothing()
    {
        AddAlbum("A", "Artist One", "[2001] First Album", imported: true);
        AddAlbum("A", "Artist One", "First Album (2001)", imported: false, withAudio: false);

        await BuildManager().ProcessNewLibraryItems(_library.Id);

        DispatchedRelativeFolders().Should().BeEmpty();
    }

    [Fact]
    public async Task ProcessNewLibraryItems_AlbumRowWithEmptyFolderButImportedTrack_DispatchesNothing()
    {
        AddAlbum("A", "Artist", "[2001] Album", imported: false);
        Album row = new()
        {
            Id = Guid.NewGuid(),
            Name = "Album",
            Folder = "",
            HostFolder = "",
            LibraryId = _library.Id,
            Library = _library,
            FolderId = _folder.Id,
            LibraryFolder = _folder,
        };
        Track track = new()
        {
            Id = Guid.NewGuid(),
            Name = "Track",
            Folder = "/A/Artist/[2001] Album",
            FolderId = _folder.Id,
        };
        _context.Albums.Add(row);
        _context.AlbumLibrary.Add(new(row.Id, _library.Id));
        _context.Tracks.Add(track);
        _context.LibraryTrack.Add(new(_library.Id, track.Id));
        _context.SaveChanges();

        await BuildManager().ProcessNewLibraryItems(_library.Id);

        DispatchedRelativeFolders().Should().BeEmpty();
    }

    private static DateTime WhileTheServerWasOff => DateTime.UtcNow.AddHours(-1);

    private void AgeArtist(string letter, string artist) =>
        Directory.SetLastWriteTimeUtc(
            Path.Combine(_musicRoot, letter, artist),
            DateTime.UtcNow.AddDays(-30)
        );

    private void AddImportedArtists(params (string Letter, string Artist)[] artists)
    {
        foreach ((string letter, string artist) in artists)
        {
            AddAlbum(letter, artist, "[2001] Album", imported: true);
            AgeArtist(letter, artist);
        }
    }

    private Guid SeedTrack(string letter, string artist, string fileName)
    {
        string album = Path.Combine(_musicRoot, letter, artist, "[2001] Album");
        Track row = new()
        {
            Id = Guid.NewGuid(),
            Name = fileName,
            Folder = $"/{letter}/{artist}/[2001] Album",
            FolderId = _folder.Id,
            HostFolder = album.Replace('\\', '/'),
            Filename = "/" + fileName,
        };
        _context.Tracks.Add(row);
        _context.SaveChanges();
        return row.Id;
    }

    private DateTime? MissingSince(Guid trackId) =>
        _context.Tracks.AsNoTracking().Single(track => track.Id == trackId).MissingSince;

    [Fact]
    public async Task ProcessNewLibraryItems_ChangedSinceAndUnchangedLibrary_ListsOnlyRootAndLetters()
    {
        AddImportedArtists(("A", "Artist One"), ("A", "Artist Two"), ("B", "Artist Three"));

        await BuildManager()
            .ProcessNewLibraryItems(_library.Id, changedSince: WhileTheServerWasOff);

        _counter.ListedUnder(_musicRoot).Should().Equal(".", "A", "B");
        DispatchedRelativeFolders().Should().BeEmpty();
    }

    [Fact]
    public async Task ProcessNewLibraryItems_ArtistChangedSince_DispatchesItAndLeavesTheOthersClosed()
    {
        AddImportedArtists(("A", "Artist One"), ("A", "Artist Two"));
        AddAlbum("A", "Artist One", "[2005] New Album", imported: false);

        await BuildManager()
            .ProcessNewLibraryItems(_library.Id, changedSince: WhileTheServerWasOff);

        DispatchedRelativeFolders().Should().Equal("A/Artist One");
        _counter
            .ListedUnder(_musicRoot)
            .Should()
            .NotContain(folder => folder.StartsWith("A/Artist Two"));
    }

    [Fact]
    public async Task ProcessNewLibraryItems_UnknownArtistWithAnOldTime_IsDispatched()
    {
        AddImportedArtists(("A", "Artist One"));
        AddAlbum("B", "Moved Here", "[1990] Album", imported: false);
        AgeArtist("B", "Moved Here");

        await BuildManager()
            .ProcessNewLibraryItems(_library.Id, changedSince: WhileTheServerWasOff);

        DispatchedRelativeFolders().Should().Equal("B/Moved Here");
    }

    [Fact]
    public async Task ProcessNewLibraryItems_UnknownArtistInAnUnchangedLetter_StaysClosed()
    {
        AddImportedArtists(("A", "Artist One"));
        Directory.CreateDirectory(Path.Combine(_musicRoot, "B", "Empty Artist", "Empty Album"));
        AgeArtist("B", "Empty Artist");
        Directory.SetLastWriteTimeUtc(Path.Combine(_musicRoot, "B"), DateTime.UtcNow.AddDays(-30));
        Directory.SetLastWriteTimeUtc(_musicRoot, DateTime.UtcNow.AddDays(-30));

        await BuildManager()
            .ProcessNewLibraryItems(_library.Id, changedSince: WhileTheServerWasOff);

        _counter.ListedUnder(_musicRoot).Should().Equal(".", "A", "B");
    }

    [Fact]
    public async Task ProcessNewLibraryItems_LetterFolderMovedInWithOldTimes_FindsItsArtists()
    {
        AddImportedArtists(("A", "Artist One"));
        AddAlbum("C", "Moved Artist", "[1999] Album", imported: false);
        AgeArtist("C", "Moved Artist");
        Directory.SetLastWriteTimeUtc(Path.Combine(_musicRoot, "C"), DateTime.UtcNow.AddDays(-30));

        await BuildManager()
            .ProcessNewLibraryItems(_library.Id, changedSince: WhileTheServerWasOff);

        DispatchedRelativeFolders().Should().Equal("C/Moved Artist");
    }

    [Fact]
    public async Task ProcessNewLibraryItems_ChangedSince_MarksGoneTracksOfChangedArtistsOnly()
    {
        AddImportedArtists(("A", "Artist One"), ("A", "Artist Two"));
        SeedTrack("A", "Artist One", "01 Track.mp3");
        Guid goneFromChanged = SeedTrack("A", "Artist One", "02 Gone.mp3");
        SeedTrack("A", "Artist Two", "01 Track.mp3");
        Guid goneFromUnchanged = SeedTrack("A", "Artist Two", "02 Gone.mp3");
        Directory.SetLastWriteTimeUtc(Path.Combine(_musicRoot, "A", "Artist One"), DateTime.UtcNow);

        await BuildManager()
            .ProcessNewLibraryItems(_library.Id, changedSince: WhileTheServerWasOff);

        MissingSince(goneFromChanged).Should().NotBeNull();
        MissingSince(goneFromUnchanged).Should().BeNull();
    }

    [Fact]
    public async Task ProcessNewLibraryItems_NoChangedSince_ListsEveryArtistAndAlbumFolder()
    {
        AddImportedArtists(("A", "Artist One"), ("B", "Artist Two"));

        await BuildManager().ProcessNewLibraryItems(_library.Id);

        _counter
            .ListedUnder(_musicRoot)
            .Should()
            .Contain(["A/Artist One", "A/Artist One/[2001] Album", "B/Artist Two/[2001] Album"]);
    }
}
