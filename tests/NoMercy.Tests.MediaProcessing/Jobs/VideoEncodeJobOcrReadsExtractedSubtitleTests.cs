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
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.Storage;

namespace NoMercy.Tests.MediaProcessing.Jobs;

public sealed class VideoEncodeJobOcrReadsExtractedSubtitleTests : IDisposable
{
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Instance;

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"nm-ocrx-{Guid.NewGuid():N}");

    public VideoEncodeJobOcrReadsExtractedSubtitleTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
    }

    private static MediaInfo InfoWith(string codec) =>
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
                    Codec: codec,
                    Language: "eng",
                    IsDefault: false,
                    IsForced: false,
                    Title: null
                ),
            ],
            Chapters: []
        );

    private sealed record OcrCall(string Path, int StreamIndex, IStorage? Storage);

    private sealed class Harness
    {
        public required VideoEncodeJob Job { get; init; }
        public required Mock<IStorage> Storage { get; init; }
        public required List<OcrCall> Calls { get; init; }
        public required string Stem { get; init; }
    }

    private Harness Build(string codec, params string[] existingExtensions) =>
        Build(codec, _ => false, existingExtensions);

    private Harness Build(
        string codec,
        Func<string, bool> throwFor,
        params string[] existingExtensions
    )
    {
        string share = Path.Combine(_root, $"share-{Guid.NewGuid():N}.mkv");
        File.WriteAllBytes(share, new byte[8192]);

        MediaInfo info = InfoWith(codec);
        Mock<IMediaAnalyzer> analyzer = new();
        analyzer
            .Setup(a =>
                a.AnalyzeAsync(
                    It.IsAny<string>(),
                    It.IsAny<IStorage>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .ReturnsAsync(info);

        string variant = SubtitleClassifier.ResolveVariants(info.SubtitleStreams)[0];
        OcrSidecarTarget target = new(Mock.Of<IStorage>(), "/out", "Example", variant);
        string stem = target.SidecarKey("eng", string.Empty);
        HashSet<string> existing =
        [
            .. existingExtensions.Select(extension => target.SidecarKey("eng", extension)),
        ];

        Mock<IStorage> storage = new();
        storage
            .Setup(s => s.Exists(It.IsAny<string>()))
            .Returns((string path) => existing.Contains(path));
        storage
            .Setup(s => s.AcquireLocalPathAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, CancellationToken _) => new LocalPathLease(share));

        List<OcrCall> calls = [];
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
            >(
                (path, index, _, _, _, source, _, _) =>
                {
                    calls.Add(new(path, index, source));
                    if (throwFor(path))
                        throw new InvalidOperationException("OCR ffmpeg exited with code 1");
                }
            )
            .ReturnsAsync(new SubtitleTrack("/out/x.eng.vtt", "eng", SubtitleCodecType.WebVtt, 3));

        SourceStager stager = new(
            options: new() { BlockSizeBytes = 4096, ParallelReaders = 2 },
            logger: NullLogger.Instance,
            stagingRoot: Path.Combine(_root, "staging"),
            isNetworkPath: _ => true,
            freeBytes: _ => long.MaxValue
        );

        VideoEncodeJob job = new() { LoggerFactory = NullLoggerFactory.Instance };
        typeof(VideoEncodeJob).GetField("_mediaAnalyzer", Any)!.SetValue(job, analyzer.Object);
        typeof(VideoEncodeJob).GetField("_subtitleOcrEngine", Any)!.SetValue(job, engine.Object);
        typeof(VideoEncodeJob).GetField("_sourceStager", Any)!.SetValue(job, stager);
        return new()
        {
            Job = job,
            Storage = storage,
            Calls = calls,
            Stem = stem,
        };
    }

    private static Task<int> RunOcr(Harness harness) =>
        (Task<int>)
            typeof(VideoEncodeJob)
                .GetMethod("RunBitmapSubtitleOcrAsync", Any)!
                .Invoke(
                    harness.Job,
                    [
                        new VideoEncodeJob.FileMetadata
                        {
                            Id = 1,
                            Title = "Example",
                            FileName = "Example",
                            Path = "/out",
                        },
                        "/media/example.mkv",
                        harness.Storage.Object,
                        harness.Storage.Object,
                    ]
                )!;

    [Fact]
    public async Task RunBitmapSubtitleOcrAsync_ExtractedMksExists_OcrReadsTheMksAtIndexZero()
    {
        Harness harness = Build("hdmv_pgs_subtitle", ".mks");

        await RunOcr(harness);

        OcrCall call = harness.Calls.Should().ContainSingle().Subject;
        call.Path.Should().Be($"{harness.Stem}.mks");
        call.StreamIndex.Should().Be(0);
        call.Storage.Should().BeSameAs(harness.Storage.Object);
        harness.Storage.Verify(
            s => s.AcquireLocalPathAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()),
            Times.Never
        );
    }

    [Fact]
    public async Task RunBitmapSubtitleOcrAsync_ExtractedFileMissing_OcrReadsTheStagedSourceCopy()
    {
        Harness harness = Build("hdmv_pgs_subtitle");

        await RunOcr(harness);

        OcrCall call = harness.Calls.Should().ContainSingle().Subject;
        call.Path.Should().NotBe($"{harness.Stem}.mks");
        call.Path.Should().StartWith(Path.Combine(_root, "staging"));
        call.StreamIndex.Should().Be(0);
        call.Storage.Should().BeNull();
    }

    [Fact]
    public async Task RunBitmapSubtitleOcrAsync_VttSidecarAlreadyExists_SkipsTheTrack()
    {
        Harness harness = Build("hdmv_pgs_subtitle", ".mks", ".vtt");

        int failed = await RunOcr(harness);

        failed.Should().Be(0);
        harness.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task RunBitmapSubtitleOcrAsync_ExtractedFileOcrThrows_RetriesOnceFromTheStagedCopy()
    {
        Harness harness = Build("hdmv_pgs_subtitle", path => path.EndsWith(".mks"), ".mks");

        int failed = await RunOcr(harness);

        failed.Should().Be(0);
        harness.Calls.Should().HaveCount(2);
        harness.Calls[0].Path.Should().Be($"{harness.Stem}.mks");
        harness.Calls[1].Path.Should().StartWith(Path.Combine(_root, "staging"));
        harness.Calls[1].Storage.Should().BeNull();
    }

    [Fact]
    public async Task RunBitmapSubtitleOcrAsync_ExtractedAndFallbackBothThrow_CountsTheTrackFailedOnce()
    {
        Harness harness = Build("hdmv_pgs_subtitle", _ => true, ".mks");

        int failed = await RunOcr(harness);

        failed.Should().Be(1);
        harness.Calls.Should().HaveCount(2);
    }

    [Fact]
    public async Task RunBitmapSubtitleOcrAsync_VobSubExtracted_OcrReadsTheIdxFile()
    {
        Harness harness = Build("dvd_subtitle", ".idx");

        await RunOcr(harness);

        OcrCall call = harness.Calls.Should().ContainSingle().Subject;
        call.Path.Should().Be($"{harness.Stem}.idx");
        call.StreamIndex.Should().Be(0);
    }
}
