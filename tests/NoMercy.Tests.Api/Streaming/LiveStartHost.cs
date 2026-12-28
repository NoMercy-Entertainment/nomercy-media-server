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
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Encoder.Analysis;
using NoMercy.Encoder.Codecs;
using NoMercy.Encoder.Hardware;
using NoMercy.Encoder.LiveTranscode;
using NoMercy.Encoder.LiveTranscode.Offers;
using NoMercy.NmSystem.Information;
using NoMercy.Tests.Api.Infrastructure;
using NoMercy.Tests.Api.Media;

namespace NoMercy.Tests.Api.Streaming;

/// <summary>The real server with one film of 18 seconds. Only ffmpeg, ffprobe and the measured speeds are made up.</summary>
public sealed class LiveStartHost : IDisposable
{
    public const string SessionsUrl = "/api/v1/streaming/live/sessions";

    private const string HdrTransfer = "smpte2084";

    private static readonly SpeedIndex Speeds = new(
        new()
        {
            [new(VideoCodecType.H264, "libx264", 1920, null)] = new(120, 5, default),
            [new(VideoCodecType.H265, "libx265", 1920, null)] = new(60, 2.5, default),
        }
    );

    private readonly WatchTitles _titles = new();
    private readonly WebApplicationFactory<Service.Startup> _host;
    private readonly Mock<IMediaAnalyzer> _analyzer = new();

    public string FileId { get; }

    public KeptLiveRunner Runner { get; } = new();

    public HttpClient Viewer { get; }

    public HttpClient OtherUser { get; }

    public IServiceProvider Services => _host.Services;

    public LiveSessionLimits Limits => Services.GetRequiredService<LiveSessionLimits>();

    public ILiveStreamingService Sessions => Services.GetRequiredService<ILiveStreamingService>();

    /// <param name="replaceServices">For a test that needs something this film never has.</param>
    public LiveStartHost(
        NoMercyApiFactory factory,
        MediaInfo source,
        Action<IServiceCollection>? replaceServices = null
    )
    {
        _titles.ProbeFiles();
        using (MediaContext context = new())
        {
            VideoFile film = context.VideoFiles.Single(file => file.MovieId == WatchTitles.MovieId);
            Metadata metadata = context.Metadata.Single(row => row.Id == film.MetadataId);
            metadata._video = JsonConvert.SerializeObject(
                metadata
                    .StoredVideos.Where(video => !video.IsSourceFile)
                    .Append(MakePicture(film.Filename, source.VideoStreams[0]))
            );
            metadata._audio = JsonConvert.SerializeObject(MakeSounds(film.Filename));
            context.SaveChanges();
            FileId = film.Id.ToString();
        }
        ForgetAnalysis();
        SetSource(source);
        _host = factory.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<ILiveFfmpegRunner>(Runner);
                services.AddSingleton(_analyzer.Object);
                replaceServices?.Invoke(services);
                services.AddSingleton(
                    Mock.Of<ISpeedIndexProvider>(provider => provider.Current == Speeds)
                );
            })
        );
        Viewer = _host.CreateClient().AsAuthenticated();
        OtherUser = _host.CreateClient().AsSecondaryUser();
    }

    public void Dispose()
    {
        _host.Dispose();
        ForgetAnalysis();
        _titles.Dispose();
    }

    public void SetSource(MediaInfo source) =>
        _analyzer
            .Setup(analyzer =>
                analyzer.AnalyzeAsync(
                    It.IsAny<string>(),
                    It.IsAny<string[]?>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(source);

    public void BreakSource() =>
        _analyzer
            .Setup(analyzer =>
                analyzer.AnalyzeAsync(
                    It.IsAny<string>(),
                    It.IsAny<string[]?>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ThrowsAsync(new IOException("The made-up source cannot be read"));

    /// <summary>A film with a DTS track in English and an AAC track in Japanese.</summary>
    public static MediaInfo MakeSource(string codec, int bitDepth, string transfer) =>
        new(
            FilePath: "/made-up/Film.mkv",
            Format: "matroska,webm",
            Duration: TimeSpan.FromSeconds(18),
            OverallBitRateKbps: 8000,
            FileSizeBytes: 1_000_000_000,
            VideoStreams:
            [
                new(
                    Index: 0,
                    Codec: codec,
                    Width: 1920,
                    Height: 1080,
                    FrameRate: 24,
                    BitDepth: bitDepth,
                    PixelFormat: bitDepth == 10 ? "yuv420p10le" : "yuv420p",
                    ColorPrimaries: transfer == HdrTransfer ? "bt2020" : "bt709",
                    ColorTransfer: transfer,
                    ColorSpace: null,
                    IsDefault: true,
                    BitRateKbps: 7000
                ),
            ],
            AudioStreams:
            [
                new(1, "dts", 6, 48000, 1536, "eng", IsDefault: true, IsForced: false),
                new(2, "aac", 2, 48000, 128, "jpn", IsDefault: false, IsForced: false),
            ],
            SubtitleStreams: [],
            Chapters: []
        );

    public static JObject MakeCapabilities(params string[] videoCodecs) =>
        new()
        {
            ["video_codecs"] = new JArray(videoCodecs.Cast<object>().ToArray()),
            ["audio_codecs"] = new JArray("Aac"),
            ["containers"] = new JArray("HLS"),
            ["supports_hdr"] = false,
            ["max_bitrate_kbps"] = 0,
        };

    public Task<HttpResponseMessage> StartAsync(
        JObject capabilities,
        JObject? choice = null,
        HttpClient? client = null
    )
    {
        JObject request = new()
        {
            ["video_file_id"] = FileId,
            ["client_caps"] = capabilities,
            ["start_time_seconds"] = 0,
        };
        if (choice is not null)
            request["choice"] = choice;
        return (client ?? Viewer).PostAsync(
            SessionsUrl,
            new StringContent(request.ToString(), encoding: null, "application/json")
        );
    }

    /// <returns>A choice of the 1080p target in this codec, from the offer the server makes now.</returns>
    public async Task<JObject> MakeChoiceAsync(string codec = "H264")
    {
        JObject offer = JObject.Parse(
            await Viewer.GetStringAsync($"/api/v1/streaming/offers/video/{FileId}")
        );
        string targetId = $"t:{codec}:1080p";
        offer.SelectTokens("targets[*].id").Select(id => id.ToString()).Should().Contain(targetId);
        return new() { ["offer_id"] = offer["offer_id"], ["target_id"] = targetId };
    }

    /// <summary>Starts the chosen target, which must succeed.</summary>
    /// <returns>The answer of the server.</returns>
    public async Task<JObject> StartChoiceAsync(JObject choice)
    {
        HttpResponseMessage response = await StartAsync(MakeCapabilities("H264"), choice);
        string answer = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, answer);
        return JObject.Parse(answer);
    }

    public bool IsLive(string sessionId) => Sessions.TryGetRuntime(sessionId, out _);

    private static StoredVideo MakePicture(string fileName, VideoStreamInfo stream)
    {
        StoredVideo picture = WatchTitles.MakeProbedPicture(fileName);
        picture.Facts = new()
        {
            Codec = SourceFactsReader.VideoCodecName(stream.Codec),
            Width = stream.Width,
            Height = stream.Height,
            FrameRate = stream.FrameRate,
            BitDepth = stream.BitDepth,
            Range = stream.IsHdr ? "hdr10" : "sdr",
        };
        return picture;
    }

    private static StoredAudio[] MakeSounds(string fileName) =>
        [
            MakeSound(
                fileName,
                new()
                {
                    Codec = "Dts",
                    Channels = 6,
                    Language = "eng",
                }
            ),
            MakeSound(
                fileName,
                new()
                {
                    Codec = "Aac",
                    Version = "lc",
                    Channels = 2,
                    Language = "jpn",
                }
            ),
        ];

    private static StoredAudio MakeSound(string fileName, SoundFacts facts) =>
        new()
        {
            IsSourceFile = true,
            FileName = fileName,
            Facts = facts,
        };

    // The server keeps each analysis on disk by file id; one of another test would answer here.
    private void ForgetAnalysis()
    {
        string folder = Path.Combine(AppFiles.CachePath, "analysis");
        // Deleting from a folder that does not exist yet is an error.
        Directory.CreateDirectory(folder);
        File.Delete(Path.Combine(folder, $"{FileId}.json"));
    }
}
