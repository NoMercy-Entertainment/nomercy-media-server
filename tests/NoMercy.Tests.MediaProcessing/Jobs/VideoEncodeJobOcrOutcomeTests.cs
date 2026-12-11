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
using NoMercy.Encoder.Subtitles;
using NoMercy.Events.Encoding;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.Storage;

namespace NoMercy.Tests.MediaProcessing.Jobs;

public class VideoEncodeJobOcrOutcomeTests
{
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

    private static async Task<(MethodInfo Method, object? Result)> RunAsync(bool ocrFails)
    {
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
            .Returns(
                ocrFails switch
                {
                    true => Task.FromException<SubtitleTrack>(
                        new InvalidOperationException("no model")
                    ),
                    false => Task.FromResult(
                        new SubtitleTrack(
                            "/out/example.eng.vtt",
                            "eng",
                            SubtitleCodecType.WebVtt,
                            3
                        )
                    ),
                }
            );

        VideoEncodeJob job = new() { LoggerFactory = NullLoggerFactory.Instance };
        BindingFlags any = BindingFlags.NonPublic | BindingFlags.Instance;
        typeof(VideoEncodeJob).GetField("_mediaAnalyzer", any)!.SetValue(job, analyzer.Object);
        typeof(VideoEncodeJob).GetField("_subtitleOcrEngine", any)!.SetValue(job, engine.Object);

        MethodInfo method = typeof(VideoEncodeJob).GetMethod("RunBitmapSubtitleOcrAsync", any)!;
        Mock<IStorage> storage = new();
        Task task = (Task)
            method.Invoke(
                job,
                [
                    new VideoEncodeJob.FileMetadata
                    {
                        Id = 1,
                        Title = "Example",
                        Path = "/out",
                    },
                    "/media/example.mkv",
                    storage.Object,
                    storage.Object,
                ]
            )!;
        await task;
        object? result = (method.ReturnType == typeof(Task<int>)) switch
        {
            true => ((Task<int>)task).Result,
            false => null,
        };
        return (method, result);
    }

    [Fact]
    public async Task FailedOcr_IsCountedSoTheEncodeResultCanShowIt()
    {
        (MethodInfo method, object? failed) = await RunAsync(ocrFails: true);

        method.ReturnType.Should().Be(typeof(Task<int>));
        failed.Should().Be(1);
    }

    [Fact]
    public async Task SuccessfulOcr_IsNotCountedAsFailed()
    {
        (MethodInfo method, object? failed) = await RunAsync(ocrFails: false);

        method.ReturnType.Should().Be(typeof(Task<int>));
        failed.Should().Be(0);
    }

    private static Task<int> InvokeOcr(
        CancellationToken shutdown,
        Mock<IMediaAnalyzer> analyzer,
        Mock<ISubtitleOcrEngine> engine
    )
    {
        VideoEncodeJob job = new() { LoggerFactory = NullLoggerFactory.Instance };
        BindingFlags any = BindingFlags.NonPublic | BindingFlags.Instance;
        typeof(VideoEncodeJob).GetField("_mediaAnalyzer", any)!.SetValue(job, analyzer.Object);
        typeof(VideoEncodeJob).GetField("_subtitleOcrEngine", any)!.SetValue(job, engine.Object);
        typeof(VideoEncodeJob).GetField("_shutdownToken", any)!.SetValue(job, shutdown);

        Mock<IStorage> storage = new();
        return (Task<int>)
            typeof(VideoEncodeJob)
                .GetMethod("RunBitmapSubtitleOcrAsync", any)!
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
                        storage.Object,
                        storage.Object,
                    ]
                )!;
    }

    [Fact]
    public async Task RunBitmapSubtitleOcr_ThreadsTheShutdownTokenIntoAnalysisAndOcr()
    {
        using CancellationTokenSource shutdown = new();
        CancellationToken analyzeToken = default;
        CancellationToken ocrToken = default;

        Mock<IMediaAnalyzer> analyzer = new();
        analyzer
            .Setup(a =>
                a.AnalyzeAsync(
                    It.IsAny<string>(),
                    It.IsAny<IStorage>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Callback<string, IStorage, CancellationToken>((_, _, ct) => analyzeToken = ct)
            .ReturnsAsync(InfoWithOnePgsTrack());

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
            >((_, _, _, _, ct, _, _, _) => ocrToken = ct)
            .ReturnsAsync(
                new SubtitleTrack("/out/example.eng.vtt", "eng", SubtitleCodecType.WebVtt, 3)
            );

        await InvokeOcr(shutdown.Token, analyzer, engine);

        analyzeToken.Should().Be(shutdown.Token);
        ocrToken.Should().Be(shutdown.Token);
    }

    [Fact]
    public async Task RunBitmapSubtitleOcr_HostStopDuringOcr_RethrowsInsteadOfCountingAFailure()
    {
        using CancellationTokenSource shutdown = new();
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
            .Returns(() =>
            {
                shutdown.Cancel();
                return Task.FromException<SubtitleTrack>(new OperationCanceledException());
            });

        Func<Task> act = () => InvokeOcr(shutdown.Token, analyzer, engine);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public void EncodingCompletedEvent_CarriesAnOptionalOcrFailedCount()
    {
        PropertyInfo? property = typeof(EncodingCompletedEvent).GetProperty("OcrFailedCount");

        property.Should().NotBeNull();
        property!.PropertyType.Should().Be(typeof(int));
    }
}
