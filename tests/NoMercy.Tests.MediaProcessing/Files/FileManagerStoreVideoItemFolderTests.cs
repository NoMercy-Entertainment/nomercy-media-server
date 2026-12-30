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
using Moq;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.TvShows;
using NoMercy.Encoder.Analysis;
using NoMercy.MediaProcessing.Files;
using NoMercy.NmSystem.Dto;
using NoMercy.Storage;
using NoMercy.Storage.Drivers.Local;
using NoMercy.Storage.Validation;

namespace NoMercy.Tests.MediaProcessing.Files;

// ---------------------------------------------------------------------------
// StoreVideoItem used to derive a row's Folder by searching the file's path for
// the title's own folder name, and fell back to the whole storage path when it
// was not there. A title's stored folder is often spelled differently from the
// directory on disk ("Ocean's.Thirteen" against "Oceans.Thirteen"), so those
// rows were written with a storage path for a Folder. The URL a client composes
// from that resolves for nobody, and the boot sweep then deletes the row even
// though the file is still on disk. Folder must come from the library root, as
// FileLogic's scan already does.
// ---------------------------------------------------------------------------
[Trait("Category", "Unit")]
public sealed class FileManagerStoreVideoItemFolderTests : IDisposable
{
    private readonly string _libraryRoot;

    public FileManagerStoreVideoItemFolderTests()
    {
        _libraryRoot = Path.Combine(
            Path.GetTempPath(),
            $"nm-storevideofolder-{Guid.NewGuid():N}",
            "Films"
        );
        Directory.CreateDirectory(_libraryRoot);
    }

    public void Dispose()
    {
        string parent = Path.GetDirectoryName(_libraryRoot)!;
        if (Directory.Exists(parent))
            Directory.Delete(parent, recursive: true);
    }

    private static void SetPrivateProperty(FileManager manager, string name, object? value)
    {
        PropertyInfo property =
            typeof(FileManager).GetProperty(name, BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new InvalidOperationException($"{name} not found");
        property.SetValue(manager, value);
    }

    // The scan already knows which Folder it enumerated each item from
    // (FindFiles records it into this field as it walks Folders); seeding it
    // directly here reproduces that without standing up a full scan.
    private static void SeedItemOrigin(FileManager manager, MediaFile item, Folder origin)
    {
        FieldInfo field =
            typeof(FileManager).GetField(
                "_itemOriginFolder",
                BindingFlags.NonPublic | BindingFlags.Instance
            ) ?? throw new InvalidOperationException("_itemOriginFolder not found");
        Dictionary<MediaFile, Folder> dictionary =
            (Dictionary<MediaFile, Folder>)field.GetValue(manager)!;
        dictionary[item] = origin;
    }

    private static async Task InvokeStoreVideoItem(FileManager manager, MediaFile item)
    {
        MethodInfo method =
            typeof(FileManager).GetMethod(
                "StoreVideoItem",
                BindingFlags.NonPublic | BindingFlags.Instance
            ) ?? throw new InvalidOperationException("StoreVideoItem not found");

        await (Task)method.Invoke(manager, [item])!;
    }

    // A scan narrows each library root to the title's own directory and keeps the
    // root's id, so Folders holds that title directory while LibraryRootFolders
    // holds the root the stored Folder is measured from.
    private (FileManager Manager, Func<VideoFile?> Stored) BuildManager(
        string titleDirectory,
        Action<Metadata>? onMetadata = null
    )
    {
        VideoFile? stored = null;

        Mock<IFileRepository> repoMock = new();
        repoMock
            .Setup(repo => repo.StoreMetadata(It.IsAny<Metadata>()))
            .Callback<Metadata>(metadata => onMetadata?.Invoke(metadata))
            .ReturnsAsync(Ulid.NewUlid());
        repoMock
            .Setup(repo => repo.StoreVideoFile(It.IsAny<VideoFile>()))
            .Callback<VideoFile>(videoFile => stored = videoFile)
            .Returns(Task.CompletedTask);

        LocalStorageDriver driver = new();
        Mock<IStorageFactory> factoryMock = new();
        factoryMock
            .Setup(factory => factory.For(It.IsAny<Ulid>(), It.IsAny<Ulid>(), It.IsAny<string>()))
            .Returns(new LocalStorage(driver, new StoragePathGuard([], driver)));

        FileManager manager = new(
            repoMock.Object,
            factoryMock.Object,
            new Mock<IMediaAnalyzer>().Object,
            TestFilenameParser.Default
        );

        Ulid rootId = Ulid.NewUlid();
        Ulid driverId = Ulid.NewUlid();
        SetPrivateProperty(
            manager,
            "LibraryRootFolders",
            new List<Folder>
            {
                new()
                {
                    Id = rootId,
                    Path = _libraryRoot,
                    DriverId = driverId,
                },
            }
        );
        SetPrivateProperty(
            manager,
            "Folders",
            new List<Folder>
            {
                new()
                {
                    Id = rootId,
                    Path = titleDirectory,
                    DriverId = driverId,
                },
            }
        );

        return (manager, () => stored);
    }

    [Theory]
    [InlineData("Made.Up.Film.(2007).mp4", 1)]
    [InlineData("Made.Up.Film.(2007).m3u8", 0)]
    public async Task StoreVideoItem_SingleFile_IsListedForTheOfferAndNotAsAQuality(
        string fileName,
        int entries
    )
    {
        string onDisk = Path.Combine(_libraryRoot, "Made.Up.Film.(2007)");
        Directory.CreateDirectory(onDisk);
        MediaFile item = new() { Path = Path.Combine(onDisk, fileName), Size = 1_500_000 };
        Metadata? metadata = null;
        (FileManager manager, _) = BuildManager(onDisk, scanned => metadata = scanned);
        SetPrivateProperty(
            manager,
            "Movie",
            new Movie
            {
                Id = 1,
                Title = "Made Up Film",
                Folder = "/Made.Up.Film.(2007)",
            }
        );

        await InvokeStoreVideoItem(manager, item);

        metadata!
            .StoredVideos.Select(video => (video.IsSourceFile, video.FileName, video.FileSize))
            .Should()
            .Equal(Enumerable.Repeat((true, $"/{fileName}", (long?)1_500_000), entries));
        metadata.Video.Should().BeEmpty();
    }

    [Fact]
    public async Task StoreVideoItem_TitleFolderSpelledDifferentlyOnDisk_StoresTheLibraryRelativeFolder()
    {
        string onDisk = Path.Combine(_libraryRoot, "Oceans.Thirteen.(2007)");
        Directory.CreateDirectory(onDisk);
        MediaFile item = new()
        {
            Path = Path.Combine(onDisk, "Oceans.Thirteen.(2007).NoMercy.mp4"),
        };

        (FileManager manager, Func<VideoFile?> stored) = BuildManager(onDisk);
        SetPrivateProperty(
            manager,
            "Movie",
            new Movie
            {
                Id = 298,
                Title = "Ocean's Thirteen",
                Folder = "/Ocean's.Thirteen.(2007)",
            }
        );

        await InvokeStoreVideoItem(manager, item);

        stored().Should().NotBeNull();
        stored()!.Folder.Should().Be("/Oceans.Thirteen.(2007)");
        stored()!.Filename.Should().Be("/Oceans.Thirteen.(2007).NoMercy.mp4");
    }

    [Fact]
    public async Task StoreVideoItem_EpisodeInASeasonFolder_KeepsTheFullPathBelowTheLibraryRoot()
    {
        string titleDirectory = Path.Combine(_libraryRoot, "Haikyu!!.(2014)");
        string onDisk = Path.Combine(titleDirectory, "Haikyu.S01E01");
        Directory.CreateDirectory(onDisk);
        MediaFile item = new() { Path = Path.Combine(onDisk, "Haikyu.S01E01.NoMercy.m3u8") };

        (FileManager manager, Func<VideoFile?> stored) = BuildManager(titleDirectory);
        SetPrivateProperty(
            manager,
            "Show",
            new Tv
            {
                Id = 60863,
                Title = "Haikyu!!",
                Folder = "/Haikyuu!!.(2014)",
            }
        );

        await InvokeStoreVideoItem(manager, item);

        stored().Should().NotBeNull();
        stored()!.Folder.Should().Be("/Haikyu!!.(2014)/Haikyu.S01E01");
    }

    [Fact]
    public async Task StoreVideoItem_ItemTaggedWithOriginFolder_UsesThatFolder_NotASubstringMatch()
    {
        // An empty-root folder's derived title path is bare ("Show.(2013)",
        // no library-root prefix) — a substring every deeper path ending in
        // the same title segment also contains. Folders.FirstOrDefault(f =>
        // itemPath.Contains(f.Path)) picked whichever folder happened to be
        // first in the list, regardless of which folder the item actually
        // came from (issue #55, contributing cause #4). The scan already
        // knows the real origin; StoreVideoItem must trust that over
        // re-deriving it by substring.
        string realTitleDirectory = Path.Combine(
            _libraryRoot,
            "Marvels",
            "TV.Shows",
            "Show.(2013)"
        );
        Directory.CreateDirectory(realTitleDirectory);
        MediaFile item = new()
        {
            Path = Path.Combine(realTitleDirectory, "Show.S01E01.NoMercy.mkv"),
        };

        VideoFile? stored = null;
        Mock<IFileRepository> repoMock = new();
        repoMock
            .Setup(repo => repo.StoreMetadata(It.IsAny<Metadata>()))
            .ReturnsAsync(Ulid.NewUlid());
        repoMock
            .Setup(repo => repo.StoreVideoFile(It.IsAny<VideoFile>()))
            .Callback<VideoFile>(videoFile => stored = videoFile)
            .Returns(Task.CompletedTask);

        LocalStorageDriver driver = new();
        Mock<IStorageFactory> factoryMock = new();
        factoryMock
            .Setup(factory => factory.For(It.IsAny<Ulid>(), It.IsAny<Ulid>(), It.IsAny<string>()))
            .Returns(new LocalStorage(driver, new StoragePathGuard([], driver)));

        FileManager manager = new(
            repoMock.Object,
            factoryMock.Object,
            new Mock<IMediaAnalyzer>().Object,
            TestFilenameParser.Default
        );

        Ulid emptyRootShare = Ulid.NewUlid();
        Ulid realShare = Ulid.NewUlid();
        Ulid driverId = Ulid.NewUlid();
        Folder realFolder = new()
        {
            Id = realShare,
            Path = realTitleDirectory,
            DriverId = driverId,
        };

        SetPrivateProperty(
            manager,
            "LibraryRootFolders",
            new List<Folder>
            {
                new()
                {
                    Id = realShare,
                    Path = _libraryRoot,
                    DriverId = driverId,
                },
            }
        );
        SetPrivateProperty(
            manager,
            "Folders",
            new List<Folder>
            {
                // Listed first, so an unguarded substring match picks it.
                new()
                {
                    Id = emptyRootShare,
                    Path = "Show.(2013)",
                    DriverId = driverId,
                },
                realFolder,
            }
        );
        SetPrivateProperty(
            manager,
            "Show",
            new Tv
            {
                Id = 60863,
                Title = "Show",
                Folder = "/Show.(2013)",
            }
        );

        SeedItemOrigin(manager, item, realFolder);

        await InvokeStoreVideoItem(manager, item);

        stored.Should().NotBeNull();
        stored!.Share.Should().Be(realShare.ToString());
    }
}
