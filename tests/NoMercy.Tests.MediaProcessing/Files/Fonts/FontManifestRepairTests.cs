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

using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using Newtonsoft.Json.Linq;
using NoMercy.Database;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Storage;
using NoMercy.MediaProcessing.Files.Fonts;
using NoMercy.Storage;
using NoMercy.Storage.Drivers.Local;
using NoMercy.Storage.Validation;
using NoMercy.Tests.Common;

namespace NoMercy.Tests.MediaProcessing.Files.Fonts;

[Trait("Category", "Unit")]
public sealed class FontManifestRepairTests : IDisposable
{
    private const string Old = "[{\"file\":\"fonts/One.ttf\",\"mime_type\":\"font/ttf\"}]";

    private readonly string _root;
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<MediaContext> _options;
    private readonly Mock<IStorageFactory> _storageFactory = new();
    private readonly FontManifestRepair _repair;

    public FontManifestRepairTests()
    {
        _root = Path.Combine(Path.GetTempPath(), $"nm-font-repair-job-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_root);

        _connection = new("Data Source=:memory:");
        _connection.Open();
        _options = new DbContextOptionsBuilder<MediaContext>().UseSqlite(_connection).Options;
        using (MediaContext context = new(_options))
            context.Database.EnsureCreated();

        Mock<IDbContextFactory<MediaContext>> contextFactory = new();
        contextFactory
            .Setup(factory => factory.CreateDbContextAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new MediaContext(_options));

        _repair = new(contextFactory.Object, _storageFactory.Object);
    }

    public void Dispose()
    {
        _connection.Dispose();
        Directory.Delete(_root, recursive: true);
        GC.SuppressFinalize(this);
    }

    private Ulid AddFolder(IStorage? storage)
    {
        Ulid folderId = Ulid.NewUlid();
        using MediaContext context = new(_options);
        if (!context.Drivers.Any())
            context.Drivers.Add(
                new()
                {
                    Id = Driver.SystemLocalDriverId,
                    Name = "local",
                    Type = "local",
                }
            );
        context.Folders.Add(
            new()
            {
                Id = folderId,
                Path = $"/media/{folderId}",
                DriverId = Driver.SystemLocalDriverId,
            }
        );
        context.SaveChanges();
        if (storage is not null)
            _storageFactory
                .Setup(factory => factory.For(folderId, Driver.SystemLocalDriverId, string.Empty))
                .Returns(storage);
        return folderId;
    }

    private IStorage LocalStorageOf(string root)
    {
        LocalStorageDriver driver = new();
        return new LocalStorage(driver, new StoragePathGuard([root], driver));
    }

    private string MakeRelease(string name, string manifest)
    {
        string folder = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.Combine(folder, "fonts"));
        File.WriteAllBytes(
            Path.Combine(folder, "fonts", "One.ttf"),
            FontFixtures.Ttf((3, 1, $"Made Up {name}"))
        );
        File.WriteAllText(Path.Combine(folder, "fonts.json"), manifest);
        return folder;
    }

    private void AddVideoFile(Ulid folderId, string hostFolder)
    {
        using MediaContext context = new(_options);
        context.VideoFiles.Add(
            new()
            {
                Filename = $"/{Guid.NewGuid():N}.m3u8",
                HostFolder = hostFolder,
                Share = folderId.ToString(),
            }
        );
        context.SaveChanges();
    }

    private static string FamilyOf(string folder) =>
        string.Join(
            ",",
            JArray
                .Parse(File.ReadAllText(Path.Combine(folder, "fonts.json")))[0]["family"]
                ?.Values<string>()
                ?? []
        );

    [Fact]
    public async Task RunAsync_ReleaseWithOldManifest_FillsFamilyAndIsComplete()
    {
        string release = MakeRelease("Alpha", Old);
        Ulid folderId = AddFolder(LocalStorageOf(_root));
        AddVideoFile(folderId, release);

        FontRepairResult result = await _repair.RunAsync();

        result.Should().Be(new FontRepairResult(1, true));
        FamilyOf(release).Should().Be("made up alpha");
    }

    [Fact]
    public async Task RunAsync_TwoVideoFilesInOneFolder_RepairsTheManifestOnce()
    {
        string release = MakeRelease("Alpha", Old);
        Ulid folderId = AddFolder(LocalStorageOf(_root));
        AddVideoFile(folderId, release);
        AddVideoFile(folderId, release);

        FontRepairResult result = await _repair.RunAsync();

        result.Repaired.Should().Be(1);
    }

    [Fact]
    public async Task RunAsync_SecondRun_RepairsNothing()
    {
        string release = MakeRelease("Alpha", Old);
        Ulid folderId = AddFolder(LocalStorageOf(_root));
        AddVideoFile(folderId, release);
        await _repair.RunAsync();

        FontRepairResult result = await _repair.RunAsync();

        result.Should().Be(new FontRepairResult(0, true));
    }

    [Fact]
    public async Task RunAsync_OfflineFolder_IsSkippedAndTheRunIsNotComplete()
    {
        Mock<IStorage> offline = new();
        offline.Setup(s => s.Exists(string.Empty)).Returns(false);
        Ulid folderId = AddFolder(offline.Object);
        AddVideoFile(folderId, "Show/Season 1");

        FontRepairResult result = await _repair.RunAsync();

        result.Should().Be(new FontRepairResult(0, false));
        offline.Verify(s => s.Write(It.IsAny<string>(), It.IsAny<byte[]>()), Times.Never);
    }

    [Fact]
    public async Task RunAsync_OneFolderThrows_TheOtherFolderIsStillRepaired()
    {
        string release = MakeRelease("Alpha", Old);
        Mock<IStorage> broken = new();
        broken.Setup(s => s.Exists(string.Empty)).Returns(true);
        broken
            .Setup(s => s.CombinePath(It.IsAny<string>(), It.IsAny<string[]>()))
            .Throws(new IOException("bad folder"));
        Ulid brokenId = AddFolder(broken.Object);
        Ulid goodId = AddFolder(LocalStorageOf(_root));
        AddVideoFile(brokenId, "Show/One");
        AddVideoFile(goodId, release);

        FontRepairResult result = await _repair.RunAsync();

        result.Should().Be(new FontRepairResult(1, false));
        FamilyOf(release).Should().Be("made up alpha");
    }

    [Fact]
    public async Task RunAsync_VideoFileWithoutAKnownFolder_IsSkippedAndTheRunStaysComplete()
    {
        AddVideoFile(Ulid.NewUlid(), "Show/One");

        FontRepairResult result = await _repair.RunAsync();

        result.Should().Be(new FontRepairResult(0, true));
    }
}
