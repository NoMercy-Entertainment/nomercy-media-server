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

using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NoMercy.Api.Middleware;
using NoMercy.Authorization;
using NoMercy.Authorization.LiveIngest;
using NoMercy.Database.Models.Media;
using NoMercy.Encoder.Analysis;
using NoMercy.Encoder.Composition;
using NoMercy.Encoder.Infrastructure;
using NoMercy.Encoder.LiveTranscode.Offers;
using NoMercy.MediaProcessing.Files.PlaybackFacts;
using NoMercy.NmSystem.Configuration;
using NoMercy.NmSystem.Monitoring;
using NoMercy.Storage;
using NoMercy.Tests.Encoder.Integration;
using Xunit;
using Xunit.Abstractions;

namespace NoMercy.Tests.Api.Media;

/// <summary>A probe of a large file on a remote drive, with the real ffprobe and the real file route.</summary>
[Trait("Category", "Media")]
public sealed class LargeRemoteFileProbeTests(ITestOutputHelper output) : IAsyncLifetime
{
    private const long MostBytesForAProbe = 64L * 1024 * 1024;

    // The smallest file with the box that LargeRemoteFile looks for.
    private static readonly byte[] EmptyMp4 = [0, 0, 0, 8, .. "moov"u8];

    private readonly int _portBefore = RuntimeServerSettings.Current.InternalServerPort;
    private readonly LiveIngestKeyStore _keys = new();
    private readonly MediaActivityMonitor _playback = new();
    private readonly List<string> _usedKeys = [];
    private readonly PlaybackFactsFile _file = MakeFile();
    private readonly HttpClient _client = new();
    private LargeRemoteFile _content = new(EmptyMp4);
    private WebApplication? _server;

    public async Task InitializeAsync()
    {
        RuntimeServerSettings.Current.InternalServerPort = FindFreePort() - 1;
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.ConfigureKestrel(kestrel =>
            kestrel.Listen(IPAddress.Loopback, LiveIngestInput.Port)
        );
        ServedFolderRegistry folders = new();
        folders.Add(_file.FolderId, _file.DriverId, "");
        builder.Services.AddSingleton<IServedFolderRegistry>(folders);
        builder.Services.AddSingleton<ILiveIngestKeyStore>(_keys);
        builder.Services.AddSingleton(_playback);
        builder.Services.AddSingleton(MakeRemoteStorage());
        builder.Services.AddSingleton(
            Mock.Of<IUserCache>(users => users.FolderIds == new[] { _file.FolderId })
        );
        _server = builder.Build();
        _server.Use(
            async (context, next) =>
            {
                _usedKeys.Add(context.Request.Headers[LiveIngestInput.KeyHeader].ToString());
                await next(context);
            }
        );
        _server.UseMiddleware<FolderAccessMiddleware>();
        _server.UseMiddleware<DynamicStaticFilesMiddleware>();
        await _server.StartAsync();
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        if (_server is not null)
            await _server.DisposeAsync();
        RuntimeServerSettings.Current.InternalServerPort = _portBefore;
    }

    private static int FindFreePort()
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private static PlaybackFactsFile MakeFile()
    {
        Ulid folderId = Ulid.NewUlid();
        return new()
        {
            MetadataId = Ulid.NewUlid(),
            FolderId = folderId,
            DriverId = Ulid.NewUlid(),
            HostFolder = "/Film #1",
            Filename = "/film #1.mp4",
            ServedPath = $"/{folderId}/Film #1/film #1.mp4",
        };
    }

    private IStorageFactory MakeRemoteStorage()
    {
        Mock<IStorage> storage = new();
        storage.Setup(remote => remote.Exists("Film #1/film #1.mp4")).Returns(true);
        storage.Setup(remote => remote.Size(It.IsAny<string>())).Returns(() => _content.Length);
        storage
            .Setup(remote => remote.SizeAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _content.Length);
        storage
            .Setup(remote => remote.OpenRead(It.IsAny<string>()))
            .Returns(() => _content.OpenRead());
        Mock<IStorageFactory> storages = new();
        storages
            .Setup(factory => factory.For(_file.FolderId, _file.DriverId, ""))
            .Returns(storage.Object);
        return storages.Object;
    }

    private static async Task<byte[]> MakeMp4Async(string ffmpegPath)
    {
        string path = Path.Combine(Path.GetTempPath(), $"nm-large-remote-{Guid.NewGuid():N}.mp4");
        string[] arguments =
        [
            "-hide_banner",
            .. (string[])["-f", "lavfi", "-i", "testsrc2=size=320x180:rate=24:duration=2"],
            .. (string[])["-f", "lavfi", "-i", "sine=duration=2"],
            .. (string[])["-c:v", "libx264", "-pix_fmt", "yuv420p", "-c:a", "aac", "-ac", "2"],
            path,
        ];
        try
        {
            ProcessResult made = await new ProcessRunner(
                NullLogger<ProcessRunner>.Instance
            ).RunAsync(ffmpegPath, arguments, workingDirectory: null, CancellationToken.None);
            made.ExitCode.Should().Be(0, made.StdErr);
            return await File.ReadAllBytesAsync(path);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private PlaybackFactsProbe MakeProbe(string ffmpegPath)
    {
        ProcessRunner processRunner = new(NullLogger<ProcessRunner>.Instance);
        EncoderOptions options = new()
        {
            FfmpegPathOverride = ffmpegPath,
            FfprobePathOverride = NoMercyFfmpegProbe.ResolveFfprobePath(ffmpegPath),
        };
        return new(
            MakeRemoteStorage(),
            new(
                new MediaAnalyzer(processRunner, Mock.Of<IStorage>(), options),
                new Hdr10PlusReader(processRunner, options)
            ),
            _keys
        );
    }

    private async Task<HttpStatusCode> ReadFirstBytesAsync(string key)
    {
        LiveIngestInput input = LiveIngestInput.Make(_file.ServedPath ?? "", key);
        using HttpRequestMessage request = new(HttpMethod.Get, input.Url);
        request.Headers.Add(LiveIngestInput.KeyHeader, key);
        request.Headers.Range = new RangeHeaderValue(0, 7);
        using HttpResponseMessage response = await _client.SendAsync(request);
        return response.StatusCode;
    }

    [SkippableFact]
    public async Task LargeRemoteFile_IsProbedWithoutReadingItWhole()
    {
        string? ffmpegPath = NoMercyFfmpegProbe.ResolveFfmpegPath();
        Skip.If(ffmpegPath is null, "ffmpeg is not installed.");
        _content = new(await MakeMp4Async(ffmpegPath));

        ProbedFacts? facts = await MakeProbe(ffmpegPath).ProbeAsync(_file, CancellationToken.None);

        output.WriteLine($"read {_content.BytesRead} of {_content.Length} bytes");
        StoredVideo? video = facts?.Videos.Should().ContainSingle().Subject;
        (video?.Container, video?.FileSize, video?.Facts?.Codec, video?.Facts?.Width)
            .Should()
            .Be(("mp4", _content.Length, "H264", 320));
        SoundFacts? sound = facts?.Sounds.Should().ContainSingle().Subject.Facts;
        (sound?.Codec, sound?.Channels).Should().Be(("Aac", 2));
        _content.BytesRead.Should().BeLessThan(MostBytesForAProbe);
        _playback.IsActive.Should().BeFalse("a probe is no playback");
        (await ReadFirstBytesAsync(_usedKeys[0])).Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task ReadWithAKey_CountsAsPlaybackUnlessTheKeyIsForAProbe(
        bool isForProbe,
        bool countsAsPlayback
    )
    {
        string servedPath = _file.ServedPath ?? "";
        string key = isForProbe ? _keys.IssueForProbe(servedPath) : _keys.Issue(servedPath);

        HttpStatusCode status = await ReadFirstBytesAsync(key);

        status.Should().Be(HttpStatusCode.PartialContent);
        _playback.IsActive.Should().Be(countsAsPlayback);
    }

    [Fact]
    public async Task ReadWithAMadeUpKey_IsRefused()
    {
        HttpStatusCode status = await ReadFirstBytesAsync("made-up");

        status.Should().Be(HttpStatusCode.Unauthorized);
        _content.BytesRead.Should().Be(0);
    }
}
