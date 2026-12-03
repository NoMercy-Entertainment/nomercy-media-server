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
using NoMercy.Encoder.Progress;
using NoMercy.Events;
using NoMercy.Events.Encoding;
using NoMercy.MediaProcessing.Jobs.MediaJobs.Support;

namespace NoMercy.Tests.Encoder.Integration;

/// <summary>
/// Tests for EventBusProgressObserver — verifies that OnProgress publishes
/// an EncodingProgressBroadcastedEvent to the configured event bus, and that
/// it is silent when no bus is configured.
/// </summary>
[Collection("EventBusProgressObserver")]
public sealed class EventBusProgressObserverTests : IDisposable
{
    // Reset the static EventBusProvider between tests via reflection.
    private static void ResetEventBusProvider()
    {
        FieldInfo? field = typeof(EventBusProvider).GetField(
            "_instance",
            BindingFlags.NonPublic | BindingFlags.Static
        );
        field?.SetValue(null, null);
    }

    public EventBusProgressObserverTests()
    {
        ResetEventBusProvider();
    }

    public void Dispose()
    {
        ResetEventBusProvider();
    }

    private static EncodingProgress MakeProgress(double percent = 42.5, int pid = 1234) =>
        new(
            CorrelationId: "test-corr-1",
            PercentComplete: percent,
            Elapsed: TimeSpan.FromSeconds(10),
            EstimatedRemaining: TimeSpan.FromSeconds(14),
            CurrentFps: 24.0,
            CurrentSpeed: 1.5,
            CurrentStage: "video",
            CurrentOperation: "encoding",
            BitrateKbps: 4000,
            Bitrate: "4000kb/s",
            ProcessId: pid,
            CurrentTimeSeconds: 10.0,
            DurationSeconds: 120.0
        );

    [Fact]
    public void OnProgress_WhenEventBusConfigured_PublishesEvent()
    {
        // Arrange — wire up an InMemoryEventBus and capture published events.
        InMemoryEventBus bus = new();
        List<EncodingProgressBroadcastedEvent> captured = [];

        bus.Subscribe<EncodingProgressBroadcastedEvent>(
            (evt, _) =>
            {
                captured.Add(evt);
                return Task.CompletedTask;
            }
        );

        EventBusProvider.Configure(bus);

        EventBusProgressObserver observer = new(
            jobId: 99,
            title: "Test Movie",
            baseFolder: "/media/test",
            sharePath: "/share/test",
            videoStreams: ["1080p"],
            audioStreams: ["AAC"],
            subtitleStreams: ["EN"],
            hasGpu: true,
            isHdr: false
        );

        EncodingProgress progress = MakeProgress(percent: 42.5, pid: 1234);

        // Act
        observer.OnProgress(progress);

        // Assert
        captured.Should().HaveCount(1);
        EncodingProgressBroadcastedEvent published = captured[0];
        published.Should().NotBeNull();
        published.Source.Should().Be("Encoder");
        published.ProgressData.Should().NotBeNull();

        // Verify key fields via dynamic reflection on the anonymous ProgressData object.
        object data = published.ProgressData;
        Type dataType = data.GetType();

        int id = (int)(dataType.GetProperty("id")?.GetValue(data) ?? -1);
        id.Should().Be(99);

        string title = (string)(dataType.GetProperty("title")?.GetValue(data) ?? "");
        title.Should().Be("Test Movie");

        double pct = (double)(dataType.GetProperty("progress")?.GetValue(data) ?? -1.0);
        pct.Should().BeApproximately(42.5, 0.001);

        int processId = (int)(dataType.GetProperty("process_id")?.GetValue(data) ?? -1);
        processId.Should().Be(1234);

        bool hasGpu = (bool)(dataType.GetProperty("has_gpu")?.GetValue(data) ?? false);
        hasGpu.Should().BeTrue();
    }

    [Fact]
    public void OnProgress_WhenEventBusNotConfigured_DoesNotThrow()
    {
        // Arrange — EventBusProvider is not configured (reset in constructor).
        EventBusProvider.IsConfigured.Should().BeFalse();

        EventBusProgressObserver observer = new(jobId: 1, title: "Unconfigured Test");

        EncodingProgress progress = MakeProgress();

        // Act + Assert — must not throw.
        Action act = () => observer.OnProgress(progress);
        act.Should().NotThrow();
    }

    private static List<string> CaptureMessages(
        EventBusProgressObserver observer,
        Action<EventBusProgressObserver> act
    )
    {
        InMemoryEventBus bus = new();
        List<string> messages = [];
        bus.Subscribe<EncodingProgressBroadcastedEvent>(
            (evt, _) =>
            {
                string message = (string)(
                    evt.ProgressData.GetType().GetProperty("message")?.GetValue(evt.ProgressData)
                    ?? ""
                );
                lock (messages)
                    messages.Add(message);
                return Task.CompletedTask;
            }
        );
        EventBusProvider.Configure(bus);
        act(observer);
        Thread.Sleep(200);
        lock (messages)
            return [.. messages];
    }

    [Theory]
    [InlineData("Analyze", "Analyzing source")]
    [InlineData("Validate", "Checking streams")]
    [InlineData("Plan", "Planning encode")]
    [InlineData("Build", "Building ffmpeg command")]
    [InlineData("Finalize", "Finalizing playlists")]
    [InlineData("Thumbnails", "Generating thumbnail sprites")]
    public void OnStageStarted_NamedStage_PublishesWhatTheStageDoes(string stage, string expected)
    {
        using EventBusProgressObserver observer = new(jobId: 1, title: "T");

        List<string> messages = CaptureMessages(observer, o => o.OnStageStarted(stage));

        messages.Should().Contain(expected);
        messages.Should().NotContain(m => m.StartsWith("Stage:"));
    }

    [Fact]
    public void OnStageStarted_EncodeWithCopiedVideoAndAudioAndSubtitles_NamesEachStream()
    {
        using EventBusProgressObserver observer = new(
            jobId: 1,
            title: "T",
            videoStreams: ["0:1920x1080_copy"],
            audioStreams: ["0:eng_ac3", "1:eng_aac"],
            subtitleStreams: ["0:eng_WebVtt"]
        );

        List<string> messages = CaptureMessages(observer, o => o.OnStageStarted("Encode"));

        messages
            .Should()
            .Contain(
                "Copying video 1080p; encoding audio: eng AC3, eng AAC; converting subtitles: eng WebVTT"
            );
    }

    [Fact]
    public void OnStageStarted_EncodeWithTranscodedVideo_NamesResolutionAndCodec()
    {
        using EventBusProgressObserver observer = new(
            jobId: 1,
            title: "T",
            videoStreams: ["0:1920x1080_libx265"]
        );

        List<string> messages = CaptureMessages(observer, o => o.OnStageStarted("Encode"));

        messages.Should().Contain("Encoding video 1080p HEVC");
    }

    [Fact]
    public void OnProgress_AudioOnlySlice_PublishesAudioMessageWithLanguageAndCodec()
    {
        using EventBusProgressObserver observer = new(
            jobId: 1,
            title: "T",
            audioStreams: ["0:jpn_opus"]
        );

        List<string> messages = CaptureMessages(observer, o => o.OnProgress(MakeProgress()));

        messages.Should().Contain("Encoding audio: jpn OPUS");
    }
}
