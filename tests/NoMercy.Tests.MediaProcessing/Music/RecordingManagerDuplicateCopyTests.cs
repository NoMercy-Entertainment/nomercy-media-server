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

using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Music;
using NoMercy.MediaProcessing.Artists;
using NoMercy.MediaProcessing.Jobs.Dto;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.MediaProcessing.Music;
using NoMercy.MediaProcessing.MusicGenres;
using NoMercy.MediaProcessing.Recordings;
using NoMercy.NmSystem.Dto;
using NoMercy.Providers.MusicBrainz.Models;
using NoMercy.Storage;
using NoMercy.Storage.Drivers.Local;
using NoMercy.Storage.Validation;

namespace NoMercy.Tests.MediaProcessing.Music;

/// <summary>
/// Two copies of one track sat in a library. The relocate step moved the occupant of the
/// target name aside and moved the other copy in; the next pass picked the other copy and
/// swapped back. A duplicate stays on disk as it is, and the same copy wins every pass.
/// </summary>
[Trait("Category", "Unit")]
public sealed class RecordingManagerDuplicateCopyTests : IDisposable
{
    private const string DisplacedMarker = ".repair-displaced-";

    private readonly string _driveRoot;
    private readonly IStorage _storage;
    private readonly RecordingManager _manager;
    private readonly Folder _libraryFolder;
    private readonly string _libraryRoot;
    private readonly MusicBrainzReleaseAppends _release = new() { Title = "Synthetic Album" };
    private readonly MusicBrainzTrack _track = new()
    {
        Id = Guid.NewGuid(),
        Title = "Synthetic Track",
        Position = 1,
        Length = 180000,
        Recording = new() { Id = Guid.NewGuid() },
    };

    public RecordingManagerDuplicateCopyTests()
    {
        _driveRoot = Path.Combine(Path.GetTempPath(), $"nm-dup-copy-{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(_driveRoot, "Music"));

        LocalStorageDriver driver = new();
        _storage = new LocalStorage(driver, new StoragePathGuard([_driveRoot], driver));

        _libraryFolder = new()
        {
            Id = Ulid.NewUlid(),
            DriverId = Ulid.NewUlid(),
            Path = "Music",
        };
        _libraryRoot = _storage.GetFullPath("Music").Replace('\\', '/');

        Mock<IRecordingRepository> recordings = new();
        recordings
            .Setup(repository =>
                repository.RepointTrackFile(
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    It.IsAny<TrackFilePlacement>()
                )
            )
            .ReturnsAsync(0);

        Mock<IStorageFactory> factory = new();
        factory
            .Setup(f => f.For(It.IsAny<Ulid>(), It.IsAny<Ulid>(), It.IsAny<string>()))
            .Returns(_storage);

        _manager = new(
            recordings.Object,
            Mock.Of<IMusicGenreRepository>(),
            Mock.Of<IArtistRepository>(),
            driver,
            factory.Object,
            NullLogger<RecordingManager>.Instance
        )
        {
            ReadOccupantFacts = (_, _) =>
                Task.FromResult<(string? Title, TimeSpan Duration)?>((_track.Title, TimeSpan.Zero)),
        };
    }

    public void Dispose()
    {
        if (Directory.Exists(_driveRoot))
            Directory.Delete(_driveRoot, recursive: true);
    }

    private string TargetPath()
    {
        MusicNamingContext context = MusicEncodeDispatcher.NamingContextFor(_release, _track);
        string relative = PicardNaming.Sanitize(
            $"{PicardNaming.BuildDirectory(context)}/{PicardNaming.BuildFileName(context)}.mp3"
        );
        return $"{_libraryRoot}/{relative}";
    }

    private static string WriteFile(string absolutePath, string contents)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(absolutePath)!);
        File.WriteAllText(absolutePath, contents);
        return absolutePath.Replace('\\', '/');
    }

    private string LibraryFile(params string[] parts) =>
        Path.Combine([_driveRoot, "Music", .. parts]);

    private List<string> FilesOnDisk() =>
        Directory
            .GetFiles(Path.Combine(_driveRoot, "Music"), "*", SearchOption.AllDirectories)
            .Select(file => file.Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .ToList();

    private MediaFile Scanned(string path) =>
        new()
        {
            Path = path,
            Name = Path.GetFileName(path),
            Parsed = new() { Title = _track.Title, TrackNumber = 1 },
            FFprobe = new() { Format = new() { Tags = new() { ["title"] = _track.Title } } },
        };

    private List<(MediaFile, AudioTagModel)> ScanPass(bool reverse)
    {
        List<string> files = FilesOnDisk();
        if (reverse)
            files.Reverse();
        return files.Select(f => (Scanned(f), new AudioTagModel { Duration = 180 })).ToList();
    }

    private async Task<string> OnePass(bool reverse)
    {
        Dictionary<Guid, MediaFile> resolved = AudioImportJob.ResolveFilesForTracks(
            [_track],
            ScanPass(reverse)
        );
        MediaFile winner = resolved[_track.Id];
        await _manager.RelocateToPicardLayout(
            _release,
            _track,
            winner,
            _libraryFolder,
            _libraryRoot
        );
        return winner.Path;
    }

    [Fact]
    public async Task RelocateToPicardLayout_OccupantAtTargetConfirmsTheTrack_DoesNotDisplaceIt()
    {
        string target = WriteFile(TargetPath().Replace(_libraryRoot, LibraryFile()), "occupant");
        string incoming = WriteFile(LibraryFile("Incoming", "copy.mp3"), "incoming");
        MediaFile mediaFile = Scanned(incoming);

        await _manager.RelocateToPicardLayout(
            _release,
            _track,
            mediaFile,
            _libraryFolder,
            _libraryRoot
        );

        File.ReadAllText(target).Should().Be("occupant");
        File.ReadAllText(incoming).Should().Be("incoming");
        FilesOnDisk().Should().NotContain(file => file.Contains(DisplacedMarker));
        mediaFile.Path.Should().Be(TargetPath());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TwoCopiesOfOneTrack_SecondPass_MovesNothing(bool reverse)
    {
        WriteFile(TargetPath().Replace(_libraryRoot, LibraryFile()), "at-target");
        WriteFile(LibraryFile("Incoming", "copy.mp3"), "incoming");

        string firstWinner = await OnePass(reverse);
        List<string> afterFirst = FilesOnDisk();
        string secondWinner = await OnePass(reverse);

        FilesOnDisk().Should().Equal(afterFirst);
        secondWinner.Should().Be(firstWinner);
        afterFirst.Should().NotContain(file => file.Contains(DisplacedMarker));
        afterFirst.Should().HaveCount(2);
    }
}
