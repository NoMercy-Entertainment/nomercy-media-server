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
using NoMercy.Authorization.LiveIngest;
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
    /// <summary>What ffprobe says about a film in HDR10 with DTS-HD MA sound.</summary>
    public const string MovieFile = """
        {"streams": [
            {"codec_type": "video", "codec_name": "hevc", "profile": "Main 10", "width": 1920, "height": 800,
             "pix_fmt": "yuv420p10le", "color_transfer": "smpte2084", "avg_frame_rate": "24000/1001",
             "duration": "1000.0"},
            {"codec_type": "audio", "codec_name": "dts", "profile": "DTS-HD MA", "channels": 6,
             "tags": {"language": "eng"}}
        ],
         "format": {"format_name": "matroska,webm", "duration": "1000.0", "bit_rate": "9500000"}}
        """;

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

    /// <param name="remoteFileSize">Makes the library remote, with files of this many bytes.</param>
    public ProbeLibrary(long? remoteFileSize = null)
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
        Probe = MakeProbe(remoteFileSize);
    }

    /// <summary>Every input that ffprobe got, in order.</summary>
    public List<string> ProbedInputs { get; } = [];

    /// <summary>The key of every read from the server's own file route.</summary>
    public List<string> ProbeKeys { get; } = [];

    public LiveIngestKeyStore IngestKeys { get; } = new();

    /// <summary>What happens while ffprobe runs, before it answers.</summary>
    public Func<CancellationToken, Task>? WhileProbing { get; set; }

    public PlaybackFactsStore Store { get; }

    public PlaybackFactsProbe Probe { get; }

    // A remote library: its texts can be read, its media can only be asked for its size.
    private static IStorage MakeRemoteStorage(IStorage disk, long fileSize)
    {
        Mock<IStorage> storage = new();
        storage
            .Setup(remote => remote.CombinePath(It.IsAny<string>(), It.IsAny<string[]>()))
            .Returns((string folder, string[] names) => disk.CombinePath(folder, names));
        storage
            .Setup(remote =>
                remote.ReadAllTextAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())
            )
            .Returns((string path, CancellationToken ct) => disk.ReadAllTextAsync(path, ct));
        storage
            .Setup(remote => remote.SizeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(fileSize);
        return storage.Object;
    }

    private PlaybackFactsProbe MakeProbe(long? remoteFileSize)
    {
        LocalStorageDriver driver = new();
        LocalStorage storage = new(driver, new StoragePathGuard([_root], driver));
        Mock<IStorageFactory> storages = new();
        storages
            .Setup(factory => factory.For(_folderId, Driver.SystemLocalDriverId, string.Empty))
            .Returns(remoteFileSize is { } size ? MakeRemoteStorage(storage, size) : storage);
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
            .Returns(
                async (string _, string[] arguments, string? _, CancellationToken ct) =>
                {
                    if (WhileProbing is { } during)
                        await during(ct);
                    return new ProcessResult(
                        ExitCode: 0,
                        Answer(arguments),
                        StdErr: "",
                        TimeSpan.Zero
                    );
                }
            );
        return new(
            storages.Object,
            new(
                new MediaAnalyzer(ffprobe.Object, storage, Options),
                new Hdr10PlusReader(ffprobe.Object, Options)
            ),
            IngestKeys
        );
    }

    private string Answer(string[] arguments)
    {
        string input = arguments[^1];
        bool isServed = input.StartsWith("http://");
        string servedPath = isServed ? Uri.UnescapeDataString(new Uri(input).AbsolutePath) : "";
        if (isServed)
            OpenServedFile(servedPath, arguments);
        if (arguments.Contains("-show_frames"))
            return input.Contains("plus") ? Hdr10PlusFrame : PlainFrame;

        ProbedInputs.Add(input);
        if (isServed)
        {
            string served = Path.Join(_root, servedPath[servedPath.IndexOf('/', 1)..]);
            // ffprobe answers for a served playlist with what its pieces hold.
            return File.ReadAllText(served.EndsWith(".m3u8") ? $"{served}.probe" : served);
        }

        return File.ReadAllText(input[(input.LastIndexOf('|') + 1)..].Replace("concat:", ""));
    }

    /// <summary>The server opens a file only for a live key, as FolderAccessMiddleware does.</summary>
    private void OpenServedFile(string servedPath, string[] arguments)
    {
        string header = arguments[Array.IndexOf(arguments, "-headers") + 1];
        string key = header.Replace($"{LiveIngestInput.KeyHeader}: ", "").TrimEnd();
        if (!IngestKeys.TryValidate(key, servedPath) || !IngestKeys.IsForProbe(key))
            throw new InvalidOperationException($"No probe key for '{servedPath}'");

        ProbeKeys.Add(key);
    }

    public void WriteFile(string relativePath, string content)
    {
        string path = Path.Combine(_root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path) ?? _root);
        File.WriteAllText(path, content);
    }

    public void WriteBytes(string relativePath, byte[] content)
    {
        WriteFile(relativePath, "");
        File.WriteAllBytes(Path.Combine(_root, relativePath), content);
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

    /// <summary>A track as a scan of before left it: a file in the library and no facts.</summary>
    public Guid AddTrack(string folder, string fileName, string content)
    {
        WriteFile($"{folder}{fileName}", content);
        Guid id = Guid.NewGuid();
        using MediaContext context = new(_options);
        context.Tracks.Add(
            new()
            {
                Id = id,
                Name = "Synthetic Track",
                FolderId = _folderId,
                Folder = $"/{folder}",
                HostFolder = Path.Combine(_root, folder),
                Filename = fileName,
                LibraryFolder = null!,
                Metadata = null!,
            }
        );
        context.SaveChanges();
        return id;
    }

    public Metadata? ReadTrackRow(Guid trackId)
    {
        using MediaContext context = new(_options);
        return context
            .Tracks.AsNoTracking()
            .Include(track => track.Metadata)
            .Single(track => track.Id == trackId)
            .Metadata;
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
