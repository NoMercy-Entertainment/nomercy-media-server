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
using Moq;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Storage;
using NoMercy.Encoder.Analysis;
using NoMercy.Encoder.Composition;
using NoMercy.Encoder.Infrastructure;
using NoMercy.Encoder.LiveTranscode.Offers;
using NoMercy.MediaProcessing.Files.PlaybackFacts;
using NoMercy.Storage;
using NoMercy.Storage.Drivers.Local;
using NoMercy.Storage.Validation;

namespace NoMercy.Tests.MediaProcessing.Files.PlaybackFacts;

/// <summary>
/// A library folder on disk with its rows. The content of a media file is what ffprobe says
/// about it, so only the process itself is made up.
/// </summary>
public sealed class ProbeLibrary : IDisposable
{
    private const string Hdr10PlusFrame = """
        {"frames": [{"side_data_list": [
            {"side_data_type": "H.26[45] User Data Unregistered SEI message"},
            {"side_data_type": "HDR Dynamic Metadata SMPTE2094-40 (HDR10+)", "application version": 1}
        ]}]}
        """;
    private const string PlainFrame = """
        {"frames": [{"side_data_list": [{"side_data_type": "H.26[45] User Data Unregistered SEI message"}]}]}
        """;

    private static readonly EncoderOptions Options = new() { FfprobePathOverride = "ffprobe" };

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        $"nm-playback-facts-{Guid.NewGuid():N}"
    );
    private readonly SqliteConnection _connection = new("Data Source=:memory:");
    private readonly DbContextOptions<MediaContext> _options;
    private readonly Ulid _folderId = Ulid.NewUlid();

    public ProbeLibrary()
    {
        Directory.CreateDirectory(_root);
        _connection.Open();
        _options = new DbContextOptionsBuilder<MediaContext>().UseSqlite(_connection).Options;
        using MediaContext context = new(_options);
        context.Database.EnsureCreated();
        context.Folders.Add(
            new()
            {
                Id = _folderId,
                Path = "/media",
                DriverId = Driver.SystemLocalDriverId,
                Driver = new()
                {
                    Id = Driver.SystemLocalDriverId,
                    Name = "local",
                    Type = "local",
                },
            }
        );
        context.SaveChanges();

        Mock<IDbContextFactory<MediaContext>> contexts = new();
        contexts
            .Setup(factory => factory.CreateDbContextAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new MediaContext(_options));
        Store = new PlaybackFactsStore(contexts.Object);
        Probe = MakeProbe();
    }

    /// <summary>Every input that ffprobe got, in order.</summary>
    public List<string> ProbedInputs { get; } = [];

    public PlaybackFactsStore Store { get; }

    public PlaybackFactsProbe Probe { get; }

    private PlaybackFactsProbe MakeProbe()
    {
        LocalStorageDriver driver = new();
        LocalStorage storage = new(driver, new StoragePathGuard([_root], driver));
        Mock<IStorageFactory> storages = new();
        storages
            .Setup(factory => factory.For(_folderId, Driver.SystemLocalDriverId, string.Empty))
            .Returns(storage);
        Mock<IProcessRunner> ffprobe = new();
        ffprobe
            .Setup(runner =>
                runner.RunAsync(
                    It.IsAny<string>(),
                    It.IsAny<string[]>(),
                    It.IsAny<string?>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(
                (string _, string[] arguments, string? _, CancellationToken _) =>
                    new(ExitCode: 0, Answer(arguments), StdErr: "", TimeSpan.Zero)
            );
        return new(
            storages.Object,
            new(
                new MediaAnalyzer(ffprobe.Object, storage, Options),
                new Hdr10PlusReader(ffprobe.Object, Options)
            )
        );
    }

    private string Answer(string[] arguments)
    {
        string input = arguments[^1];
        if (arguments.Contains("-show_frames"))
            return input.Contains("plus") ? Hdr10PlusFrame : PlainFrame;

        ProbedInputs.Add(input);
        return File.ReadAllText(input[(input.LastIndexOf('|') + 1)..].Replace("concat:", ""));
    }

    public void WriteFile(string relativePath, string content)
    {
        string path = Path.Combine(_root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? _root);
        File.WriteAllText(path, content);
    }

    public Ulid AddRow(
        string folder,
        string fileName,
        List<StoredVideo> videos,
        List<StoredAudio> sounds
    )
    {
        string hostFolder = Path.Combine(_root, folder);
        Metadata metadata = new()
        {
            Filename = fileName,
            Folder = $"/{folder}",
            HostFolder = hostFolder,
            Type = MediaType.Movie,
            StoredVideos = videos,
            StoredAudios = sounds,
        };
        using MediaContext context = new(_options);
        context.VideoFiles.Add(
            new()
            {
                Filename = fileName,
                Folder = $"/{folder}",
                HostFolder = hostFolder,
                Share = _folderId.ToString(),
                Metadata = metadata,
            }
        );
        context.SaveChanges();
        return metadata.Id;
    }

    public Metadata ReadRow(Ulid metadataId)
    {
        using MediaContext context = new(_options);
        return context.Metadata.AsNoTracking().Single(metadata => metadata.Id == metadataId);
    }

    public void Dispose()
    {
        _connection.Dispose();
        Directory.Delete(_root, recursive: true);
    }
}
