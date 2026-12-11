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
using NoMercy.Database.Models.TvShows;
using NoMercy.Encoder.Analysis;
using NoMercy.MediaProcessing.Files;
using NoMercy.NmSystem.Dto;
using NoMercy.Storage;
using NoMercy.Storage.Drivers.Local;
using NoMercy.Storage.Validation;

namespace NoMercy.Tests.MediaProcessing.Files;

// ---------------------------------------------------------------------------
// #732: a rescan of one show on a NAS took 64 minutes. Every file of the show is
// re-stored on a rescan, and each storage call is a round trip there. Storing a
// file that did not change must not ask the share the same question twice.
// ---------------------------------------------------------------------------
[Trait("Category", "Unit")]
public sealed class FileManagerRescanStorageCallTests : IDisposable
{
    private readonly string _root;
    private readonly string _titleDirectory;

    public FileManagerRescanStorageCallTests()
    {
        _root = Path.Combine($"nm-rescancalls-{Guid.NewGuid():N}", "Shows");
        _titleDirectory = Path.Combine(_root, "Placeholder.Show.(2020)");
        Directory.CreateDirectory(_titleDirectory);
    }

    public void Dispose()
    {
        string parent = Path.GetDirectoryName(_root)!;
        if (Directory.Exists(parent))
            Directory.Delete(parent, recursive: true);
    }

    private string WriteHlsEpisode(string episodeName)
    {
        string episodeDirectory = Path.Combine(_titleDirectory, episodeName);
        Directory.CreateDirectory(Path.Combine(episodeDirectory, "video_1920x1080"));
        Directory.CreateDirectory(Path.Combine(episodeDirectory, "audio_jpn_aac"));
        Directory.CreateDirectory(Path.Combine(episodeDirectory, "subtitles"));

        File.WriteAllText(
            Path.Combine(episodeDirectory, $"{episodeName}.m3u8"),
            "#EXTM3U\n#EXT-X-MEDIA:TYPE=AUDIO,URI=\"audio_jpn_aac/audio.m3u8\"\n"
                + "#EXT-X-STREAM-INF:BANDWIDTH=1\nvideo_1920x1080/video.m3u8\n"
        );
        File.WriteAllText(
            Path.Combine(episodeDirectory, "video_1920x1080", "video.m3u8"),
            "#EXTM3U"
        );
        File.WriteAllText(Path.Combine(episodeDirectory, "video_1920x1080", "seg0.ts"), "x");
        File.WriteAllText(Path.Combine(episodeDirectory, "audio_jpn_aac", "audio.m3u8"), "#EXTM3U");
        File.WriteAllText(Path.Combine(episodeDirectory, "audio_jpn_aac", "seg0.aac"), "x");
        File.WriteAllText(Path.Combine(episodeDirectory, "subtitles", "eng.full.vtt"), "WEBVTT");
        File.WriteAllText(Path.Combine(episodeDirectory, "thumbs_320x180.vtt"), "WEBVTT");
        File.WriteAllText(Path.Combine(episodeDirectory, "thumbs_320x180.webp"), "x");

        return Path.Combine(episodeDirectory, $"{episodeName}.m3u8");
    }

    private (FileManager Manager, CountingStorage Counter) BuildManager()
    {
        Mock<IFileRepository> repoMock = new();
        repoMock
            .Setup(repo => repo.StoreMetadata(It.IsAny<Metadata>()))
            .ReturnsAsync(Ulid.NewUlid());
        repoMock
            .Setup(repo => repo.StoreVideoFile(It.IsAny<VideoFile>()))
            .Returns(Task.CompletedTask);

        LocalStorageDriver driver = new();
        (IStorage storage, CountingStorage counter) = CountingStorage.Wrap(
            new LocalStorage(driver, new StoragePathGuard([], driver))
        );
        Mock<IStorageFactory> factoryMock = new();
        factoryMock
            .Setup(factory => factory.For(It.IsAny<Ulid>(), It.IsAny<Ulid>(), It.IsAny<string>()))
            .Returns(storage);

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
                    Path = _root,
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
                    Path = _titleDirectory,
                    DriverId = driverId,
                },
            }
        );
        SetPrivateProperty(
            manager,
            "Show",
            new Tv
            {
                Id = 1,
                Title = "Placeholder Show",
                Folder = "/Placeholder.Show.(2020)",
            }
        );

        return (manager, counter);
    }

    private static void SetPrivateProperty(FileManager manager, string name, object? value)
    {
        PropertyInfo property = typeof(FileManager).GetProperty(
            name,
            BindingFlags.NonPublic | BindingFlags.Instance
        ) ?? throw new InvalidOperationException($"{name} not found");
        property.SetValue(manager, value);
    }

    private static async Task<bool> StoreVideoItem(FileManager manager, string path)
    {
        MethodInfo method = typeof(FileManager).GetMethod(
            "StoreVideoItem",
            BindingFlags.NonPublic | BindingFlags.Instance
        ) ?? throw new InvalidOperationException("StoreVideoItem not found");

        return await (Task<bool>)method.Invoke(manager, [new MediaFile { Path = path }])!;
    }

    [Fact]
    public async Task StoreVideoItem_UnchangedHlsEpisode_AsksTheShareEachQuestionOnce()
    {
        string master = WriteHlsEpisode("Placeholder.Show.S01E01");
        (FileManager manager, CountingStorage counter) = BuildManager();

        bool stored = await StoreVideoItem(manager, master);

        stored.Should().BeTrue();
        counter.Repeated().Should().BeEmpty();
    }

    [Fact]
    public async Task StoreVideoItem_UnchangedHlsEpisode_ListsTheEpisodeFolderOnce()
    {
        string master = WriteHlsEpisode("Placeholder.Show.S01E01");
        (FileManager manager, CountingStorage counter) = BuildManager();

        await StoreVideoItem(manager, master);

        counter
            .Calls.Count(call =>
                call.StartsWith("List ", StringComparison.Ordinal)
                && call.EndsWith("/Placeholder.Show.S01E01", StringComparison.Ordinal)
            )
            .Should()
            .Be(1, string.Join(" ; ", counter.Calls));
    }

    [Fact]
    public async Task StoreVideoItem_TwoFilesInOneFolder_ListsTheSharedFolderOnce()
    {
        string folder = Path.Combine(_titleDirectory, "Season.01");
        Directory.CreateDirectory(folder);
        string first = Path.Combine(folder, "Placeholder.Show.S01E01.mp4");
        string second = Path.Combine(folder, "Placeholder.Show.S01E02.mp4");
        File.WriteAllText(first, "x");
        File.WriteAllText(second, "x");
        (FileManager manager, CountingStorage counter) = BuildManager();

        await StoreVideoItem(manager, first);
        await StoreVideoItem(manager, second);

        counter.Repeated().Should().BeEmpty();
    }
}
