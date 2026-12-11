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
using Serilog.Events;
using Logger = NoMercy.NmSystem.SystemCalls.Logger;

namespace NoMercy.Tests.MediaProcessing.Files;

// ---------------------------------------------------------------------------
// #732: the rescan of a large show logged nothing between "found the files" and
// the end, so a slow job could not be told from a stuck one. A progress line at
// a named interval says where it is without one line per file.
// ---------------------------------------------------------------------------
[Trait("Category", "Unit")]
public sealed class FileManagerRescanProgressTests : IDisposable
{
    private readonly string _root;
    private readonly string _titleDirectory;
    private readonly int _originalInterval = RescanProgressSettings.FilesPerProgressLine;

    public FileManagerRescanProgressTests()
    {
        _root = Path.Combine($"nm-rescanprogress-{Guid.NewGuid():N}", "Shows");
        _titleDirectory = Path.Combine(_root, "Placeholder.Show.(2020)");
        Directory.CreateDirectory(_titleDirectory);
    }

    public void Dispose()
    {
        RescanProgressSettings.FilesPerProgressLine = _originalInterval;
        string parent = Path.GetDirectoryName(_root)!;
        if (Directory.Exists(parent))
            Directory.Delete(parent, recursive: true);
    }

    private static void SetPrivateProperty(FileManager manager, string name, object? value)
    {
        PropertyInfo property = typeof(FileManager).GetProperty(
            name,
            BindingFlags.NonPublic | BindingFlags.Instance
        ) ?? throw new InvalidOperationException($"{name} not found");
        property.SetValue(manager, value);
    }

    private FileManager BuildManager(int fileCount)
    {
        Mock<IFileRepository> repoMock = new();
        repoMock
            .Setup(repo => repo.StoreMetadata(It.IsAny<Metadata>()))
            .ReturnsAsync(Ulid.NewUlid());
        repoMock
            .Setup(repo => repo.StoreVideoFile(It.IsAny<VideoFile>()))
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
                    Path = _root,
                    DriverId = driverId,
                },
            }
        );
        Folder titleFolder = new()
        {
            Id = rootId,
            Path = _titleDirectory,
            DriverId = driverId,
        };
        SetPrivateProperty(manager, "Folders", new List<Folder> { titleFolder });
        SetPrivateProperty(
            manager,
            "Show",
            new Tv
            {
                Id = 4242,
                Title = "Placeholder Show",
                Folder = "/Placeholder.Show.(2020)",
            }
        );

        ConcurrentBag<MediaFile> files = [];
        for (int episode = 1; episode <= fileCount; episode++)
        {
            string path = Path.Combine(_titleDirectory, $"Placeholder.Show.S01E{episode:00}.mp4");
            File.WriteAllText(path, "x");
            files.Add(
                new()
                {
                    Path = path,
                    Parsed = new()
                    {
                        FilePath = path,
                        Season = 1,
                        Episode = episode,
                    },
                }
            );
        }

        SetPrivateProperty(
            manager,
            "Files",
            new List<MediaFolderExtend>
            {
                new()
                {
                    Path = _titleDirectory,
                    Name = "Placeholder.Show.(2020)",
                    Files = files,
                },
            }
        );

        return manager;
    }

    private static async Task<List<string>> StoreTvShow(FileManager manager)
    {
        List<string> lines = [];
        void Capture(NoMercy.NmSystem.Dto.LogEntry entry)
        {
            if (entry.LogLevel == LogEventLevel.Information)
                lock (lines)
                    lines.Add(entry.Message);
        }

        Logger.LogEmitted += Capture;
        try
        {
            MethodInfo method = typeof(FileManager).GetMethod(
                "StoreTvShow",
                BindingFlags.NonPublic | BindingFlags.Instance
            ) ?? throw new InvalidOperationException("StoreTvShow not found");
            await (Task)method.Invoke(manager, [])!;
        }
        finally
        {
            Logger.LogEmitted -= Capture;
        }

        lock (lines)
            return [.. lines.Where(line => line.Contains("files") && line.Contains("of"))];
    }

    [Fact]
    public async Task StoreTvShow_TwentyFiveFilesAtAnIntervalOfTen_LogsThreeProgressLinesNamingTheShow()
    {
        RescanProgressSettings.FilesPerProgressLine = 10;
        FileManager manager = BuildManager(25);

        List<string> lines = await StoreTvShow(manager);

        List<string> progress =
        [
            .. lines.Where(line => line.Contains("(4242)") && line.Contains("storing")),
        ];
        progress.Should().HaveCount(3);
        progress[0].Should().Contain("10 of 25 files");
        progress[1].Should().Contain("20 of 25 files");
        progress[2].Should().Contain("25 of 25 files");
    }
}
