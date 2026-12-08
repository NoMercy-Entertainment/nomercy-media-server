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
using FluentAssertions;
using Moq;
using NoMercy.Encoder.Progress;
using NoMercy.Events;
using NoMercy.Events.Encoding;
using NoMercy.MediaProcessing.Jobs.MediaJobs.Support;

namespace NoMercy.Tests.MediaProcessing.Jobs;

[Collection("EventBusProvider")]
public class EncodeProgressSpanTests
{
    private static EncodingProgress ProgressAt(double percent) =>
        new(
            CorrelationId: "made-up",
            PercentComplete: percent,
            Elapsed: TimeSpan.FromSeconds(5),
            EstimatedRemaining: TimeSpan.FromSeconds(5),
            CurrentFps: 24.0,
            CurrentSpeed: 1.0,
            CurrentStage: "video",
            CurrentOperation: null,
            CurrentTimeSeconds: 12
        );

    private static object? Field(object data, string name) =>
        data.GetType().GetProperty(name)?.GetValue(data);

    private static IEventBus? CurrentBus() =>
        (IEventBus?)
            typeof(EventBusProvider)
                .GetField("_instance", BindingFlags.NonPublic | BindingFlags.Static)!
                .GetValue(null);

    private static void SetBus(IEventBus? bus) =>
        typeof(EventBusProvider)
            .GetField("_instance", BindingFlags.NonPublic | BindingFlags.Static)!
            .SetValue(null, bus);

    private static List<object> Capture(
        Action<EventBusProgressObserver> act,
        EncodeProgressSpan? span
    )
    {
        List<object> published = [];
        Mock<IEventBus> bus = new();
        bus.Setup(b =>
                b.PublishAsync(
                    It.IsAny<EncodingProgressBroadcastedEvent>(),
                    It.IsAny<CancellationToken>()
                )
            )
            .Callback<EncodingProgressBroadcastedEvent, CancellationToken>(
                (e, _) => published.Add(e.ProgressData)
            )
            .Returns(Task.CompletedTask);

        IEventBus? previous = CurrentBus();
        try
        {
            EventBusProvider.Configure(bus.Object);
            using EventBusProgressObserver observer = new(jobId: 1, title: "Made Up", span: span);
            act(observer);
        }
        finally
        {
            SetBus(previous);
        }
        return published;
    }

    [Fact]
    public void Overall_EndOfOneBundleAndStartOfTheNext_AreTheSameValue()
    {
        EncodeProgressSpan first = new(BundleIndex: 0, BundleCount: 2);
        EncodeProgressSpan second = new(BundleIndex: 1, BundleCount: 2);

        double endOfFirst = first.Overall(100);
        double startOfSecond = second.Overall(0);

        startOfSecond.Should().Be(endOfFirst);
    }

    [Fact]
    public void Overall_LastBundleAtHundredPercent_LeavesRoomForFinalize()
    {
        EncodeProgressSpan last = new(BundleIndex: 1, BundleCount: 2);

        double value = last.Overall(100);

        value.Should().BeLessThan(100).And.Be(EncodeProgressSpan.FinalizeStart);
    }

    [Fact]
    public void Finalize_StepProgress_RunsFromTheEndOfTheBundlesToOneHundred()
    {
        EncodeProgressSpan.Finalize(0).Should().Be(EncodeProgressSpan.FinalizeStart);
        EncodeProgressSpan.Finalize(100).Should().Be(100);
    }

    [Fact]
    public void Overall_ValueBeyondTheBundle_IsClampedInsideTheBundleSlot()
    {
        EncodeProgressSpan first = new(BundleIndex: 0, BundleCount: 2);

        first.Overall(140).Should().Be(first.Overall(100));
        first.Overall(-5).Should().Be(first.Overall(0));
    }

    [Fact]
    public void OnProgress_SecondBundle_ReportsJobProgressAndKeepsTheOldFields()
    {
        List<object> published = Capture(
            observer => observer.OnProgress(ProgressAt(50)),
            new(BundleIndex: 1, BundleCount: 2)
        );

        object data = published.Should().ContainSingle().Subject;
        ((double)Field(data, "progress")!).Should().Be(new EncodeProgressSpan(1, 2).Overall(50));
        ((double)Field(data, "bundle_progress")!).Should().Be(50);
        ((int)Field(data, "bundle_index")!).Should().Be(2);
        ((int)Field(data, "bundle_count")!).Should().Be(2);
        Field(data, "speed").Should().NotBeNull();
        Field(data, "fps").Should().NotBeNull();
        Field(data, "current_time").Should().NotBeNull();
        Field(data, "duration").Should().NotBeNull();
        Field(data, "remaining").Should().NotBeNull();
    }

    [Fact]
    public void OnStageStarted_SecondBundle_DoesNotDropTheProgressBackToZero()
    {
        List<object> published = Capture(
            observer => observer.OnStageStarted("Plan"),
            new(BundleIndex: 1, BundleCount: 2)
        );

        object data = published.Should().ContainSingle().Subject;
        ((double)Field(data, "progress")!).Should().Be(new EncodeProgressSpan(1, 2).Overall(0));
    }

    [Fact]
    public void StageAfterTheEncode_KeepsTheProgressTheEncodeReached()
    {
        EncodeProgressSpan span = new(BundleIndex: 0, BundleCount: 2);

        List<object> published = Capture(
            observer =>
            {
                observer.OnProgress(ProgressAt(98));
                observer.OnStageStarted("Publish");
                observer.OnStageCompleted("Publish", TimeSpan.FromSeconds(1));
                observer.OnCompleted();
            },
            span
        );

        published
            .Select(data => (double)Field(data, "progress")!)
            .Should()
            .Equal(span.Overall(98), span.Overall(98), span.Overall(98), span.Overall(100));
    }

    [Fact]
    public void OnProgress_SecondPassStartsOver_DoesNotMoveTheJobProgressBack()
    {
        EncodeProgressSpan span = new(BundleIndex: 0, BundleCount: 2);

        List<object> published = Capture(
            observer =>
            {
                observer.OnProgress(ProgressAt(60));
                observer.OnProgress(ProgressAt(5));
            },
            span
        );

        ((double)Field(published[1], "progress")!).Should().Be(span.Overall(60));
        ((double)Field(published[1], "bundle_progress")!).Should().Be(5);
    }

    [Fact]
    public void OnProgress_WithoutASpan_ReportsThePercentAsBefore()
    {
        List<object> published = Capture(observer => observer.OnProgress(ProgressAt(37)), null);

        object data = published.Should().ContainSingle().Subject;
        ((double)Field(data, "progress")!).Should().Be(37);
    }
}
