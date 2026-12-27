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
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NoMercy.Data.Services;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Users;
using NoMercy.MediaProcessing.Jobs;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.NmSystem.Domain;
using NoMercy.Storage;
using NoMercy.Tests.Repositories.Infrastructure;

namespace NoMercy.Tests.Repositories;

[Trait("Category", "Unit")]
public sealed class RootedHostFolderRepairTests : IDisposable
{
    private const int MovieId = 4242;
    private const string LocalRoot = "/srv/media/Films";
    private const string RemoteRoot = "/export/Films";
    private const string Rooted = "/srv/media/Films/Paper Lanterns (2019)";
    private const string Slashless = "srv/media/Films/Paper Lanterns (2019)";
    private const string FirstFile = "/Paper.Lanterns.1080p.mkv";
    private const string SecondFile = "/Paper.Lanterns.720p.mkv";

    private readonly Ulid _localDriverId = Ulid.NewUlid();
    private readonly Ulid _remoteDriverId = Ulid.NewUlid();
    private readonly Ulid _localFolderId = Ulid.NewUlid();
    private readonly Ulid _remoteFolderId = Ulid.NewUlid();
    private readonly Ulid _libraryId = Ulid.NewUlid();
    private readonly Guid _userId = Guid.NewGuid();
    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<MediaContext> _options;
    private readonly List<FileRescanJob> _queued = [];

    public RootedHostFolderRepairTests()
    {
        _connection = new("Data Source=:memory:");
        _connection.Open();

        using (SqliteCommand foreignKeys = _connection.CreateCommand())
        {
            foreignKeys.CommandText = "PRAGMA foreign_keys = OFF;";
            foreignKeys.ExecuteNonQuery();
        }

        _options = new DbContextOptionsBuilder<MediaContext>().UseSqlite(_connection).Options;

        using MediaContext context = new(_options);
        context.Database.EnsureCreated();
        context.Drivers.Add(
            new()
            {
                Id = _localDriverId,
                Name = "Disk",
                Type = "local",
            }
        );
        context.Drivers.Add(
            new()
            {
                Id = _remoteDriverId,
                Name = "Share",
                Type = "nfs",
            }
        );
        context.Folders.Add(
            new()
            {
                Id = _localFolderId,
                DriverId = _localDriverId,
                Path = LocalRoot,
            }
        );
        context.Folders.Add(
            new()
            {
                Id = _remoteFolderId,
                DriverId = _remoteDriverId,
                Path = RemoteRoot,
            }
        );
        context.Libraries.Add(
            new()
            {
                Id = _libraryId,
                Title = "Films",
                Type = MediaTypes.MovieMediaType,
            }
        );
        context.Movies.Add(
            new()
            {
                Id = MovieId,
                Title = "Paper Lanterns",
                TitleSort = "paper lanterns",
                LibraryId = _libraryId,
            }
        );
        context.SaveChanges();
    }

    public void Dispose() => _connection.Dispose();

    [Fact]
    public async Task A_repaired_row_keeps_its_id_and_its_watch_progress()
    {
        Ulid metadataId = await SeedMetadataAsync(Slashless, FirstFile);
        VideoFile file = await SeedFileAsync(Slashless, FirstFile, metadataId: metadataId);
        await SeedProgressAsync(file.Id, time: 900, lastPlayed: "2026-12-01T20:00:00Z");

        int repaired = await RunAsync(Disk(Rooted + FirstFile));

        repaired.Should().Be(1);
        await using MediaContext context = new(_options);
        VideoFile stored = await context.VideoFiles.AsNoTracking().SingleAsync();
        (stored.Id, stored.HostFolder).Should().Be((file.Id, Rooted));
        (await context.Metadata.AsNoTracking().SingleAsync()).HostFolder.Should().Be(Rooted);
        UserData progress = await context.UserData.AsNoTracking().SingleAsync();
        (progress.VideoFileId, progress.Time).Should().Be((file.Id, 900));
    }

    [Fact]
    public async Task A_right_row_beside_the_old_one_gets_the_newest_progress()
    {
        VideoFile older = await SeedFileAsync(Slashless, FirstFile);
        VideoFile right = await SeedFileAsync(Rooted, FirstFile);
        await SeedProgressAsync(older.Id, time: 900, lastPlayed: "2026-12-02T20:00:00Z");
        await SeedProgressAsync(right.Id, time: 100, lastPlayed: "2026-12-01T20:00:00Z");

        await RunAsync(Disk(Rooted + FirstFile));

        await using MediaContext context = new(_options);
        UserData progress = await context.UserData.AsNoTracking().SingleAsync();
        (progress.VideoFileId, progress.Time).Should().Be((right.Id, 900));
    }

    [Fact]
    public async Task A_row_whose_file_is_not_there_is_left_alone()
    {
        await SeedFileAsync(Slashless, FirstFile);

        int repaired = await RunAsync(Disk());

        repaired.Should().Be(0);
        (await HostFoldersAsync()).Should().Equal(Slashless);
    }

    [Fact]
    public async Task A_folder_on_a_remote_driver_is_left_alone()
    {
        const string stored = "export/Films/Paper Lanterns (2019)";
        await SeedFileAsync(stored, FirstFile, folderId: _remoteFolderId);

        int repaired = await RunAsync(Disk("/" + stored + FirstFile));

        repaired.Should().Be(0);
        (await HostFoldersAsync()).Should().Equal(stored);
        _queued.Should().BeEmpty();
    }

    [Fact]
    public async Task A_title_with_two_repaired_files_gets_one_re_read_without_the_scanned_event()
    {
        await SeedFileAsync(Slashless, FirstFile);
        await SeedFileAsync(Slashless, SecondFile);

        await RunAsync(Disk(Rooted + FirstFile, Rooted + SecondFile));

        FileRescanJob job = _queued.Should().ContainSingle().Subject;
        (job.Id, job.LibraryId, job.SkipScannedEvent).Should().Be((MovieId, _libraryId, true));
    }

    [Fact]
    public async Task A_second_run_changes_nothing()
    {
        await SeedFileAsync(Slashless, FirstFile);
        Mock<IStorageDriver> disk = Disk(Rooted + FirstFile);
        await RunAsync(disk);

        int repaired = await RunAsync(disk);

        repaired.Should().Be(0);
        _queued.Should().ContainSingle();
        (await HostFoldersAsync()).Should().Equal(Rooted);
    }

    [Fact]
    public async Task The_same_file_seen_through_the_root_working_folder_is_repaired()
    {
        await SeedFileAsync(Slashless, FirstFile);

        int repaired = await RunAsync(Disk(Rooted + FirstFile, Slashless + FirstFile));

        repaired.Should().Be(1);
        (await HostFoldersAsync()).Should().Equal(Rooted);
    }

    [Fact]
    public async Task Another_file_at_the_stored_path_is_left_alone()
    {
        await SeedFileAsync(Slashless, FirstFile);
        Mock<IStorageDriver> disk = Disk(Rooted + FirstFile, Slashless + FirstFile);
        disk.Setup(driver => driver.GetFullPath(Slashless + FirstFile))
            .Returns("/app/" + Slashless + FirstFile);

        int repaired = await RunAsync(disk);

        repaired.Should().Be(0);
        (await HostFoldersAsync()).Should().Equal(Slashless);
    }

    // Full paths are resolved as a server running from "/" resolves them.
    private static Mock<IStorageDriver> Disk(params string[] existingPaths)
    {
        Mock<IStorageDriver> driver = new();
        driver
            .Setup(d => d.CombinePath(It.IsAny<string>(), It.IsAny<string[]>()))
            .Returns<string, string[]>(
                (parent, segments) =>
                    parent.TrimEnd('/')
                    + string.Concat(segments.Select(segment => "/" + segment.TrimStart('/')))
            );
        driver.Setup(d => d.FileExists(It.IsAny<string>())).Returns<string>(existingPaths.Contains);
        driver
            .Setup(d => d.GetFullPath(It.IsAny<string>()))
            .Returns<string>(path => "/" + path.TrimStart('/'));
        return driver;
    }

    private Task<int> RunAsync(Mock<IStorageDriver> disk)
    {
        Mock<IJobDispatcher> dispatcher = new();
        dispatcher
            .Setup(d => d.DispatchJob(It.IsAny<FileRescanJob>()))
            .Callback<FileRescanJob>(_queued.Add);

        RootedHostFolderRepair repair = new(
            new TestDbContextFactory(_options),
            disk.Object,
            dispatcher.Object,
            NullLogger<RootedHostFolderRepair>.Instance
        );
        return repair.RunAsync(CancellationToken.None);
    }

    private async Task<VideoFile> SeedFileAsync(
        string hostFolder,
        string filename,
        Ulid? folderId = null,
        Ulid? metadataId = null
    )
    {
        VideoFile file = new()
        {
            Id = Ulid.NewUlid(),
            MovieId = MovieId,
            MetadataId = metadataId,
            Share = (folderId ?? _localFolderId).ToString(),
            Folder = "/Paper Lanterns (2019)",
            HostFolder = hostFolder,
            Filename = filename,
            Quality = "1080",
            Languages = "[]",
        };

        await using MediaContext context = new(_options);
        context.VideoFiles.Add(file);
        await context.SaveChangesAsync();
        return file;
    }

    private async Task<Ulid> SeedMetadataAsync(string hostFolder, string filename)
    {
        Metadata metadata = new()
        {
            Filename = filename,
            Folder = "/Paper Lanterns (2019)",
            HostFolder = hostFolder,
        };

        await using MediaContext context = new(_options);
        context.Metadata.Add(metadata);
        await context.SaveChangesAsync();
        return metadata.Id;
    }

    private async Task SeedProgressAsync(Ulid videoFileId, int time, string lastPlayed)
    {
        await using MediaContext context = new(_options);
        context.UserData.Add(
            new()
            {
                UserId = _userId,
                MovieId = MovieId,
                VideoFileId = videoFileId,
                Type = "movie",
                Time = time,
                LastPlayedDate = lastPlayed,
            }
        );
        await context.SaveChangesAsync();
    }

    private async Task<List<string>> HostFoldersAsync()
    {
        await using MediaContext context = new(_options);
        return await context
            .VideoFiles.AsNoTracking()
            .Select(file => file.HostFolder)
            .ToListAsync();
    }
}
