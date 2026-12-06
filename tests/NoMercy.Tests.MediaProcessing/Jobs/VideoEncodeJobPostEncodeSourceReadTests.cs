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
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NoMercy.Encoder.Analysis;
using NoMercy.Encoder.Codecs;
using NoMercy.Encoder.Orchestration;
using NoMercy.Encoder.Subtitles;
using NoMercy.Events;
using NoMercy.Events.Encoding;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.Storage;

namespace NoMercy.Tests.MediaProcessing.Jobs;

public sealed class VideoEncodeJobPostEncodeSourceReadTests : IDisposable
{
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Instance;

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        $"nm-postenc-{Guid.NewGuid():N}"
    );
    private readonly FieldInfo _busField = typeof(EventBusProvider).GetField(
        "_instance",
        BindingFlags.NonPublic | BindingFlags.Static
    )!;
    private readonly IEventBus? _previousBus;

    public VideoEncodeJobPostEncodeSourceReadTests()
    {
        Directory.CreateDirectory(_root);
        _previousBus = (IEventBus?)_busField.GetValue(null);
    }

    public void Dispose()
    {
        _busField.SetValue(null, _previousBus);
        Directory.Delete(_root, recursive: true);
    }

    private static MediaInfo InfoWithOnePgsTrack() =>
        new(
            FilePath: "/media/example.mkv",
            Format: "matroska",
            Duration: TimeSpan.FromMinutes(1),
            OverallBitRateKbps: 1000,
            FileSizeBytes: 1000,
            VideoStreams: [],
            AudioStreams: [],
            SubtitleStreams:
            [
                new SubtitleStreamInfo(
                    Index: 2,
                    Codec: "hdmv_pgs_subtitle",
                    Language: "eng",
                    IsDefault: false,
                    IsForced: false,
                    Title: null
                ),
            ],
            Chapters: []
        );

    private (VideoEncodeJob Job, SourceStager Stager, string Share, Mock<IStorage> Storage) Build(
        Mock<ISubtitleOcrEngine> engine
    )
    {
        string share = Path.Combine(_root, $"share-{Guid.NewGuid():N}.mkv");
        File.WriteAllBytes(share, new byte[8192]);

        Mock<IMediaAnalyzer> analyzer = new();
        analyzer
            .Setup(a =>
                a.AnalyzeAsync(
                    It.IsAny<string>(),
                    It.IsAny<IStorage>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(InfoWithOnePgsTrack());

        SourceStager stager = new(
            options: new() { BlockSizeBytes = 4096, ParallelReaders = 2 },
            logger: NullLogger.Instance,
            stagingRoot: Path.Combine(_root, "staging"),
            isNetworkPath: _ => true,
            freeBytes: _ => long.MaxValue
        );

        Mock<IStorage> storage = new();
        storage
            .Setup(s => s.AcquireLocalPathAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, CancellationToken _) => new LocalPathLease(share));

        VideoEncodeJob job = new() { LoggerFactory = NullLoggerFactory.Instance };
        typeof(VideoEncodeJob).GetField("_mediaAnalyzer", Any)!.SetValue(job, analyzer.Object);
        typeof(VideoEncodeJob).GetField("_subtitleOcrEngine", Any)!.SetValue(job, engine.Object);
        typeof(VideoEncodeJob).GetField("_sourceStager", Any)!.SetValue(job, stager);
        return (job, stager, share, storage);
    }

    private static Mock<ISubtitleOcrEngine> EngineCapturing(
        Action<string, IStorage?, IProgress<TimeSpan>?> onCall
    )
    {
        Mock<ISubtitleOcrEngine> engine = new();
        engine
            .Setup(e =>
                e.OcrAsync(
                    It.IsAny<string>(),
                    It.IsAny<int>(),
                    It.IsAny<string>(),
                    It.IsAny<SubtitleCodecType>(),
                    It.IsAny<CancellationToken>(),
                    It.IsAny<IStorage?>(),
                    It.IsAny<OcrSidecarTarget?>(),
                    It.IsAny<IProgress<TimeSpan>?>()
                )
            )
            .Callback<
                string,
                int,
                string,
                SubtitleCodecType,
                CancellationToken,
                IStorage?,
                OcrSidecarTarget?,
                IProgress<TimeSpan>?
            >((path, _, _, _, _, storage, _, progress) => onCall(path, storage, progress))
            .ReturnsAsync(new SubtitleTrack("/out/x.eng.vtt", "eng", SubtitleCodecType.WebVtt, 3));
        return engine;
    }

    private static Task<int> RunOcr(VideoEncodeJob job, IStorage storage) =>
        (Task<int>)
            typeof(VideoEncodeJob)
                .GetMethod("RunBitmapSubtitleOcrAsync", Any)!
                .Invoke(
                    job,
                    [
                        new VideoEncodeJob.FileMetadata
                        {
                            Id = 1,
                            Title = "Example",
                            Path = "/out",
                        },
                        "/media/example.mkv",
                        storage,
                        storage,
                    ]
                )!;

    [Fact]
    public async Task RunBitmapSubtitleOcrAsync_NetworkSource_OcrReadsTheStagedCopyAndTheCopyOutlivesTheCall()
    {
        string? seenPath = null;
        IStorage? seenStorage = null;
        Mock<ISubtitleOcrEngine> engine = EngineCapturing(
            (path, storage, _) =>
            {
                seenPath = path;
                seenStorage = storage;
            }
        );
        (VideoEncodeJob job, SourceStager stager, string share, Mock<IStorage> storage) = Build(
            engine
        );

        await RunOcr(job, storage.Object);

        seenPath.Should().NotBeNull();
        seenPath.Should().NotBe(share);
        seenPath!.Should().StartWith(Path.Combine(_root, "staging"));
        seenStorage.Should().BeNull();
        File.Exists(seenPath).Should().BeTrue();
        File.ReadAllBytes(seenPath).Should().Equal(File.ReadAllBytes(share));

        await (Task)
            typeof(VideoEncodeJob)
                .GetMethod("ReleaseStagedSourceAsync", Any)!
                .Invoke(job, [storage.Object, "/media/example.mkv"])!;

        File.Exists(seenPath).Should().BeFalse();
        File.Exists(share).Should().BeTrue();
        stager.Should().NotBeNull();
    }

    [Fact]
    public async Task RunBitmapSubtitleOcrAsync_FfmpegReportsTime_PublishesAProgressEventNamingTheStep()
    {
        List<EncodingProgressBroadcastedEvent> events = [];
        Mock<IEventBus> bus = new();
        bus.Setup(b =>
                b.PublishAsync(
                    It.IsAny<EncodingProgressBroadcastedEvent>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Callback<EncodingProgressBroadcastedEvent, CancellationToken>((e, _) => events.Add(e))
            .Returns(Task.CompletedTask);
        bus.Setup(b =>
                b.PublishAsync(It.IsAny<EncodingStageChangedEvent>(), It.IsAny<CancellationToken>())
            )
            .Returns(Task.CompletedTask);
        EventBusProvider.Configure(bus.Object);

        Mock<ISubtitleOcrEngine> engine = EngineCapturing(
            (_, _, progress) => progress!.Report(TimeSpan.FromSeconds(30))
        );
        (VideoEncodeJob job, _, _, Mock<IStorage> storage) = Build(engine);

        await RunOcr(job, storage.Object);

        EncodingProgressBroadcastedEvent published = events.Should().ContainSingle().Subject;
        object data = published.ProgressData;
        T Field<T>(string name) => (T)data.GetType().GetProperty(name)!.GetValue(data)!;
        Field<string>("message").Should().Be("Reading subtitles (OCR)");
        Field<int>("id").Should().Be(1);
        Field<double>("step_progress").Should().BeApproximately(50, 0.01);
        Field<double>("progress").Should().BeApproximately(97.5, 0.01);
        Field<string>("status").Should().Be("running");
    }
}
