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
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Movies;
using NoMercy.Database.Models.Storage;
using NoMercy.Database.Models.TvShows;
using NoMercy.Encoder.Analysis;
using NoMercy.Events;
using NoMercy.Events.Media;
using NoMercy.MediaProcessing.Files;
using NoMercy.NmSystem.Domain;
using NoMercy.NmSystem.Dto;
using NoMercy.NmSystem.SystemCalls;
using NoMercy.Storage;
using NoMercy.Storage.Drivers.Local;
using NoMercy.Storage.Validation;
using Serilog.Events;

namespace NoMercy.Tests.MediaProcessing.Files;

/// <summary>
/// A title folder that still holds its encoded HLS output but lost only the master
/// playlist must get the master back from disk and keep its rows (#721).
/// </summary>
[Trait("Category", "Unit")]
[Collection("EventBusProvider")]
public sealed class MissingHlsMasterIsRebuiltNotRemovedTests : IDisposable
{
    private const int FirstMovieId = 9_100_001;
    private const int TitleCount = 10;

    private readonly string _tempRoot;
    private readonly List<Ulid> _libraryIds = [];
    private readonly List<Ulid> _folderIds = [];
    private readonly List<Ulid> _driverIds = [];
    private readonly Mock<IMediaAnalyzer> _mediaAnalyzer = new();

    public MissingHlsMasterIsRebuiltNotRemovedTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"nm-master-gone-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempRoot))
            Directory.Delete(_tempRoot, recursive: true);

        using MediaContext cleanup = new();
        cleanup.FolderLibrary.RemoveRange(
            cleanup.FolderLibrary.Where(link => _libraryIds.Contains(link.LibraryId))
        );
        cleanup.Folders.RemoveRange(cleanup.Folders.Where(f => _folderIds.Contains(f.Id)));
        cleanup.Libraries.RemoveRange(cleanup.Libraries.Where(l => _libraryIds.Contains(l.Id)));
        cleanup.SaveChanges();
        cleanup.Drivers.RemoveRange(cleanup.Drivers.Where(d => _driverIds.Contains(d.Id)));
        cleanup.SaveChanges();
    }

    private static string FolderNameOf(int index) => $"Made.Up.Feature.{index:00}.({2000 + index})";

    private static string MasterNameOf(int index) => $"{FolderNameOf(index)}.NoMercy.m3u8";

    private static Movie MovieOf(int index) =>
        new()
        {
            Id = FirstMovieId + index,
            Title = $"Made Up Feature {index:00}",
            ReleaseDate = new DateTime(2000 + index, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            Folder = $"/{FolderNameOf(index)}",
        };

    private string TitleFolderOnDisk(int index) => Path.Combine(_tempRoot, FolderNameOf(index));

    private (Library Library, Folder Root) SeedLibraryOnDisk()
    {
        Ulid libraryId = Ulid.NewUlid();
        _libraryIds.Add(libraryId);
        Library library = new()
        {
            Id = libraryId,
            Title = "Made Up Features",
            Type = MediaTypes.MovieMediaType,
        };

        Driver driver = new()
        {
            Id = Ulid.NewUlid(),
            Name = $"test-driver-{Ulid.NewUlid()}",
            Type = "local",
        };
        _driverIds.Add(driver.Id);

        Folder root = new()
        {
            Id = Ulid.NewUlid(),
            Path = _tempRoot,
            DriverId = driver.Id,
        };
        _folderIds.Add(root.Id);

        using MediaContext context = new();
        context.Drivers.Add(driver);
        context.Libraries.Add(library);
        context.Folders.Add(root);
        context.FolderLibrary.Add(new(root.Id, library.Id));
        context.SaveChanges();

        for (int index = 0; index < TitleCount; index++)
        {
            Directory.CreateDirectory(TitleFolderOnDisk(index));
            File.WriteAllText(
                Path.Combine(TitleFolderOnDisk(index), MasterNameOf(index)),
                "#EXTM3U"
            );
        }

        return (library, root);
    }

    private RecordedVideoFileLocation RecordedLocationOf(Folder root, int index) =>
        new(
            root.Id.ToString(),
            $"{_tempRoot.Replace('\\', '/')}/{FolderNameOf(index)}",
            $"/{MasterNameOf(index)}"
        );

    private Mock<IFileRepository> RepositoryOf(Folder root)
    {
        Mock<IFileRepository> repoMock = new();
        repoMock
            .Setup(repository => repository.MediaType(It.IsAny<int>(), It.IsAny<Library>()))
            .ReturnsAsync(
                (int id, Library library) =>
                    (MovieOf(id - FirstMovieId), (Tv?)null, MediaTypes.MovieMediaType)
            );
        repoMock
            .Setup(repository =>
                repository.GetRecordedVideoFileLocationsByMovieIdAsync(It.IsAny<int>())
            )
            .ReturnsAsync((int id) => [RecordedLocationOf(root, id - FirstMovieId)]);
        repoMock
            .Setup(repository =>
                repository.GetRecordedVideoFileLocationsByLibraryAsync(
                    It.IsAny<Ulid>(),
                    It.IsAny<string>()
                )
            )
            .ReturnsAsync(
                Enumerable
                    .Range(0, TitleCount)
                    .ToDictionary(
                        index => FirstMovieId + index,
                        index => new List<RecordedVideoFileLocation>
                        {
                            RecordedLocationOf(root, index),
                        }
                    )
            );
        return repoMock;
    }

    private FileManager BuildManager(Mock<IFileRepository> repoMock)
    {
        LocalStorageDriver driver = new();
        IStorage storage = new LocalStorage(driver, new StoragePathGuard([], driver));
        Mock<IStorageFactory> factoryMock = new();
        factoryMock
            .Setup(factory => factory.For(It.IsAny<Ulid>(), It.IsAny<Ulid>(), It.IsAny<string>()))
            .Returns(storage);

        return new(
            repoMock.Object,
            factoryMock.Object,
            _mediaAnalyzer.Object,
            TestFilenameParser.Default
        );
    }

    private static void WriteRendition(string hostDir, string dirName)
    {
        string renditionDir = Path.Combine(hostDir, dirName);
        Directory.CreateDirectory(renditionDir);
        File.WriteAllBytes(Path.Combine(renditionDir, $"{dirName}_00000.m4s"), new byte[4096]);
        File.WriteAllBytes(Path.Combine(renditionDir, "init.mp4"), new byte[512]);
        File.WriteAllText(
            Path.Combine(renditionDir, $"{dirName}.m3u8"),
            $"#EXTM3U\n#EXTINF:6.000000,\n{dirName}_00000.m4s\n#EXT-X-ENDLIST\n"
        );
    }

    private void SetupVideoProbe(string dirName)
    {
        MediaInfo info = new(
            FilePath: dirName,
            Format: "mov,mp4,m4a,3gp,3g2,mj2",
            Duration: TimeSpan.FromSeconds(6),
            OverallBitRateKbps: 0,
            FileSizeBytes: 0,
            VideoStreams:
            [
                new VideoStreamInfo(
                    Index: 0,
                    Codec: "h264",
                    Width: 1920,
                    Height: 1080,
                    FrameRate: 23.976,
                    BitDepth: 8,
                    PixelFormat: "yuv420p",
                    ColorPrimaries: "bt709",
                    ColorTransfer: "bt709",
                    ColorSpace: "bt709",
                    IsDefault: true,
                    BitRateKbps: 0
                ),
            ],
            AudioStreams: [],
            SubtitleStreams: [],
            Chapters: []
        );

        _mediaAnalyzer
            .Setup(analyzer =>
                analyzer.AnalyzeAsync(
                    It.Is<string>(path => path.Contains(dirName)),
                    It.IsAny<IStorage>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(info);
    }

    [Fact]
    public async Task FindFiles_HlsOutputOnDiskButMasterMissing_KeepsRecordsAndRebuildsMaster()
    {
        (Library library, Folder root) = SeedLibraryOnDisk();
        string titleFolder = TitleFolderOnDisk(0);
        string masterPath = Path.Combine(titleFolder, MasterNameOf(0));
        File.Move(masterPath, masterPath + ".bak");
        WriteRendition(titleFolder, "video_1920x1080_SDR");
        WriteRendition(titleFolder, "audio_eng_aac");
        SetupVideoProbe("video_1920x1080_SDR");
        Mock<IFileRepository> repoMock = RepositoryOf(root);

        await BuildManager(repoMock).FindFiles(FirstMovieId, library);

        repoMock.Verify(
            repository => repository.DeleteVideoFilesAndMetadataByMovieIdAsync(It.IsAny<int>()),
            Times.Never,
            "the encoded output is still on disk; only the master playlist is missing"
        );
        File.Exists(masterPath).Should().BeTrue("the master is rebuilt from the output on disk");
        string master = await File.ReadAllTextAsync(masterPath);
        master.Should().Contain("video_1920x1080_SDR/").And.Contain("audio_eng_aac/");
    }

    [Fact]
    public async Task FindFiles_TitleFolderWithoutHlsOutputOrMaster_StillRemovesRecords()
    {
        (Library library, Folder root) = SeedLibraryOnDisk();
        File.Delete(Path.Combine(TitleFolderOnDisk(0), MasterNameOf(0)));
        Mock<IFileRepository> repoMock = RepositoryOf(root);
        repoMock
            .Setup(repository => repository.DeleteVideoFilesAndMetadataByMovieIdAsync(FirstMovieId))
            .ReturnsAsync(1);
        List<LogEntry> warnings = [];
        void Capture(LogEntry entry)
        {
            if (
                entry.LogLevel == LogEventLevel.Warning
                && entry.Message.Contains($"id={FirstMovieId}")
            )
                lock (warnings)
                    warnings.Add(entry);
        }
        Logger.LogEmitted += Capture;

        try
        {
            await BuildManager(repoMock).FindFiles(FirstMovieId, library);
        }
        finally
        {
            Logger.LogEmitted -= Capture;
        }

        warnings
            .Should()
            .ContainSingle(entry => entry.Message.Contains("its folder is still on disk"));
        repoMock.Verify(
            repository => repository.DeleteVideoFilesAndMetadataByMovieIdAsync(FirstMovieId),
            Times.Once,
            "a folder with no master and no HLS output holds nothing to play"
        );
        File.Exists(Path.Combine(TitleFolderOnDisk(0), MasterNameOf(0))).Should().BeFalse();
    }

    [Fact]
    public async Task FindFiles_RemovesRecordsWhoseFolderRemains_PublishesDashboardNotice()
    {
        (Library library, Folder root) = SeedLibraryOnDisk();
        File.Delete(Path.Combine(TitleFolderOnDisk(0), MasterNameOf(0)));
        Mock<IFileRepository> repoMock = RepositoryOf(root);
        repoMock
            .Setup(repository => repository.DeleteVideoFilesAndMetadataByMovieIdAsync(FirstMovieId))
            .ReturnsAsync(3);
        List<UserNotifiedEvent> notices = [];
        Mock<IEventBus> busMock = new();
        busMock
            .Setup(bus =>
                bus.PublishAsync(It.IsAny<UserNotifiedEvent>(), It.IsAny<CancellationToken>())
            )
            .Callback<UserNotifiedEvent, CancellationToken>((evt, _) => notices.Add(evt))
            .Returns(Task.CompletedTask);
        FieldInfo field = typeof(EventBusProvider).GetField(
            "_instance",
            BindingFlags.NonPublic | BindingFlags.Static
        )!;
        object? previous = field.GetValue(null);
        field.SetValue(null, busMock.Object);

        try
        {
            await BuildManager(repoMock).FindFiles(FirstMovieId, library);
        }
        finally
        {
            field.SetValue(null, previous);
        }

        UserNotifiedEvent notice = notices.Should().ContainSingle().Subject;
        notice.TitleKey.Should().Be("notifications.records_removed.title");
        notice.MessageKey.Should().Be("notifications.records_removed.message");
        notice.Args.Should().Equal("Made Up Feature 00", "3");
        notice.Type.Should().Be("warning");
        notice.UserId.Should().BeNull("every client shows it");
    }
}
