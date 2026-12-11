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
using NoMercy.Api.Controllers.V1.Streaming.Dtos;
using NoMercy.Api.Services;
using NoMercy.Authorization.LiveIngest;
using NoMercy.Data.Repositories;
using NoMercy.Database.Models.Media;
using NoMercy.Encoder.Analysis;
using NoMercy.Encoder.Codecs;
using NoMercy.Encoder.Devices;
using NoMercy.Encoder.Hardware;
using NoMercy.Encoder.LiveTranscode;
using NoMercy.Storage;
using NoMercyQueue.Core.Resources;
using Xunit;

namespace NoMercy.Tests.Api.Services;

[Trait("Category", "Unit")]
public class LiveTranscodeMaxBitrateTests
{
    [Fact]
    public async Task Start_WithoutMaxBitrate_KeepsDirectPlay()
    {
        Harness harness = new();

        LiveResult result = await harness.StartAsync(null);

        ((StartLiveSessionResponse)result.Payload!).Mode.Should().Be("direct");
        harness.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task Start_WithMaxBitrateBelowTheFile_TranscodesToARungThatFits()
    {
        Harness harness = new();

        LiveResult result = await harness.StartAsync(6000);

        ((StartLiveSessionResponse)result.Payload!).Mode.Should().NotBe("direct");
        harness.Requests.Should().ContainSingle().Which.PreferredQuality.Should().Be("720p");
    }

    [Theory]
    [InlineData(8700)]
    [InlineData(9000)]
    public async Task Start_WithMaxBitrateAtOrAboveTheFile_KeepsDirectPlay(double kbps)
    {
        Harness harness = new();

        LiveResult result = await harness.StartAsync(kbps);

        ((StartLiveSessionResponse)result.Payload!).Mode.Should().Be("direct");
        harness.Requests.Should().BeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(5_000_000_000)]
    public async Task Start_WithAnUnusableMaxBitrate_KeepsDirectPlay(double kbps)
    {
        Harness harness = new();

        LiveResult result = await harness.StartAsync(kbps);

        ((StartLiveSessionResponse)result.Payload!).Mode.Should().Be("direct");
        harness.Requests.Should().BeEmpty();
    }

    [Fact]
    public async Task Start_WhenNoRungFits_TakesTheLightestRung()
    {
        Harness harness = new();

        await harness.StartAsync(1000);

        harness.Requests.Should().ContainSingle().Which.PreferredQuality.Should().Be("480p");
    }

    [Fact]
    public async Task Start_FileLighterThanEveryRung_KeepsDirectPlay()
    {
        Harness harness = new(masterKbps: [1500]);

        LiveResult result = await harness.StartAsync(1000);

        ((StartLiveSessionResponse)result.Payload!).Mode.Should().Be("direct");
        harness.Requests.Should().BeEmpty();
    }

    // ffprobe reports no bitrate for a NoMercy HLS master; its playlist text does.
    [Fact]
    public async Task Start_HlsMasterHeavierThanTheLink_TranscodesToARungThatFits()
    {
        Harness harness = new(masterKbps: [9300]);

        await harness.StartAsync(6000);

        harness.Requests.Should().ContainSingle().Which.PreferredQuality.Should().Be("720p");
    }

    [Fact]
    public async Task Start_OneHlsVariantFitsTheLink_KeepsDirectPlay()
    {
        Harness harness = new(masterKbps: [20000, 5500]);

        LiveResult result = await harness.StartAsync(6000);

        ((StartLiveSessionResponse)result.Payload!).Mode.Should().Be("direct");
        harness.Requests.Should().BeEmpty();
    }

    // The harness's normal transcode choice is 1080p at 9000 kbps.
    [Theory]
    [InlineData(6000, "720p")]
    [InlineData(1000, "480p")]
    public async Task Start_TranscodeNeededAndNormalRungTooHeavy_StepsDown(
        double kbps,
        string expected
    )
    {
        Harness harness = new(PlaybackAction.TranscodeVideo);

        await harness.StartAsync(kbps);

        harness.Requests.Should().ContainSingle().Which.PreferredQuality.Should().Be(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(9000.0)]
    [InlineData(50000.0)]
    public async Task Start_TranscodeNeededAndLinkFastEnough_KeepsTheNormalRung(double? kbps)
    {
        Harness harness = new(PlaybackAction.TranscodeVideo);

        await harness.StartAsync(kbps);

        harness.Requests.Should().ContainSingle().Which.PreferredQuality.Should().BeNull();
    }

    private sealed class Harness
    {
        private static readonly LiveQuality[] Rungs =
        [
            Rung("1080p", 1920, 1080, 9000),
            Rung("720p", 1280, 720, 5000),
            Rung("480p", 854, 480, 2000),
        ];

        private readonly LiveTranscodeService _service;
        private readonly VideoFile _file = new()
        {
            Share = "disc",
            Folder = "/Show/Ep/",
            Filename = "Ep.mkv",
            HostFolder = "disc/Show/Ep",
        };

        public List<LiveEncodeRequest> Requests { get; } = [];

        public Harness(PlaybackAction action = PlaybackAction.DirectPlay, int[]? masterKbps = null)
        {
            if (masterKbps is not null)
                _file.Filename = "Ep.m3u8";
            string master =
                "#EXTM3U\n"
                + string.Concat(
                    (masterKbps ?? []).Select(kbps =>
                        $"#EXT-X-STREAM-INF:BANDWIDTH={kbps * 1000},RESOLUTION=1920x1080,CODECS=\"avc1.640028,mp4a.40.2\",VIDEO-RANGE=SDR\nv{kbps}.m3u8\n"
                    )
                );

            MediaInfo info = new(
                "disc/Show/Ep/Ep.mkv",
                "matroska,webm",
                TimeSpan.FromMinutes(20),
                masterKbps switch
                {
                    null => 8700,
                    _ => 0,
                },
                450_000_000,
                [
                    new VideoStreamInfo(
                        0,
                        "h264",
                        1920,
                        1080,
                        24,
                        8,
                        "yuv420p",
                        null,
                        null,
                        null,
                        true,
                        masterKbps switch
                        {
                            null => 8000,
                            _ => 0,
                        }
                    ),
                ],
                [],
                [],
                []
            );

            Mock<IStorage> storage = new();
            storage
                .Setup(s => s.CombinePath(_file.HostFolder, _file.Filename))
                .Returns(info.FilePath);
            storage
                .Setup(s => s.ReadAllTextAsync(info.FilePath, It.IsAny<CancellationToken>()))
                .ReturnsAsync(master);

            Mock<IVideoFileRepository> files = new();
            files
                .Setup(r =>
                    r.GetForUserWithMetadataAsync(
                        _file.Id,
                        It.IsAny<Guid>(),
                        It.IsAny<CancellationToken>()
                    )
                )
                .ReturnsAsync(_file);

            Mock<IMediaAnalyzer> analyzer = new();
            analyzer
                .Setup(a =>
                    a.AnalyzeAsync(
                        It.IsAny<string>(),
                        It.IsAny<string[]?>(),
                        It.IsAny<CancellationToken>()
                    )
                )
                .ReturnsAsync(info);

            Mock<IPlaybackDecisionEngine> decisions = new();
            decisions
                .Setup(d => d.Decide(It.IsAny<MediaInfo>(), It.IsAny<ClientCapabilities>()))
                .Returns(new PlaybackDecision(action, null, null));

            Mock<ILiveQualitySelector> selector = new();
            selector
                .Setup(q =>
                    q.SelectOptimal(
                        It.IsAny<MediaInfo>(),
                        It.IsAny<ClientCapabilities>(),
                        It.IsAny<SpeedIndex>(),
                        It.IsAny<IResourceBudget>()
                    )
                )
                .Returns(Rungs[0]);
            selector
                .Setup(q =>
                    q.GetAvailableQualities(
                        It.IsAny<MediaInfo>(),
                        It.IsAny<ClientCapabilities>(),
                        It.IsAny<SpeedIndex>(),
                        It.IsAny<IResourceBudget>()
                    )
                )
                .Returns(Rungs);
            selector
                .Setup(q =>
                    q.SelectForBandwidth(
                        It.IsAny<LiveQuality[]>(),
                        It.IsAny<int>(),
                        It.IsAny<double>(),
                        It.IsAny<LiveQuality>()
                    )
                )
                .Returns(
                    (LiveQuality[] available, int kbps, double fraction, LiveQuality current) =>
                        available.FirstOrDefault(r => r.BitrateKbps <= kbps * fraction)
                        ?? available[^1]
                );

            Mock<IDeviceAwareVariantSelector> variants = new();
            variants
                .Setup(v => v.ApplyDeviceCaps(It.IsAny<ClientCapabilities>(), null))
                .Returns((ClientCapabilities caps, DeviceCapabilities? _) => caps);

            LiveSessionLimits limits = new();
            SessionManager sessions = new(limits);
            LiveStreamingService streaming = new(
                NullLogger<LiveStreamingService>.Instance,
                storage.Object,
                Mock.Of<ILiveSegmentInventory>(),
                sessionManager: sessions
            );

            Mock<ILiveEncoder> encoder = new();
            encoder
                .Setup(e =>
                    e.StartAsync(It.IsAny<LiveEncodeRequest>(), It.IsAny<CancellationToken>())
                )
                .Returns(
                    (LiveEncodeRequest request, CancellationToken _) =>
                    {
                        Requests.Add(request);
                        LiveSession session = new(Ulid.NewUlid().ToString(), Rungs[1]);
                        streaming.Register(session, TimeSpan.FromSeconds(6));
                        streaming.StampRequestContext(session.SessionId, info, request.Client);
                        return Task.FromResult((ILiveSession)session);
                    }
                );

            _service = new(
                encoder.Object,
                streaming,
                new LivePlaylistBuilder(),
                sessions,
                analyzer.Object,
                selector.Object,
                decisions.Object,
                Mock.Of<ISpeedIndexProvider>(p =>
                    p.Current == new SpeedIndex(new Dictionary<SpeedKey, SpeedMeasurement>())
                ),
                Mock.Of<IResourceBudget>(),
                files.Object,
                limits,
                storage.Object,
                Mock.Of<IDeviceCapabilityRegistry>(),
                variants.Object,
                Mock.Of<ILiveIngestKeyStore>(),
                NullLogger<LiveTranscodeService>.Instance
            );
        }

        public Task<LiveResult> StartAsync(double? maxBitrateKbps) =>
            _service.StartSessionAsync(
                Guid.NewGuid(),
                new StartLiveSessionRequest(
                    _file.Id.ToString(),
                    new ClientCapabilitiesDto(null, null, ["mp4"], false, 0),
                    0,
                    null,
                    MaxBitrateKbps: maxBitrateKbps
                ),
                null,
                CancellationToken.None
            );

        private static LiveQuality Rung(string id, int width, int height, int kbps) =>
            new(id, id, width, height, VideoCodecType.H264, kbps, "libx264", false, 2.0, true);
    }
}
