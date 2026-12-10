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
using NoMercy.Events;
using NoMercy.Events.Encoding;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercyQueue;
using NoMercyQueue.Core.Interfaces;
using MediaJobDispatcher = NoMercy.MediaProcessing.Jobs.JobDispatcher;
using QueueJobDispatcher = NoMercyQueue.JobDispatcher;

namespace NoMercy.Tests.MediaProcessing.Jobs;

[Collection("EventBusProvider")]
public class EncodingQueuedAnnouncementTests
{
    [Fact]
    public void Dispatch_VideoEncodeJob_AnnouncesItsInputAsVideo()
    {
        VideoEncodeJob job = new() { InputFile = "/media/example/movie.mkv" };

        List<EncodingQueuedEvent> announced = Capture(
            dispatcher => dispatcher.Dispatch(job, job.QueueName, job.Priority),
            alreadyQueued: false
        );

        announced.Should().ContainSingle();
        announced[0].InputPath.Should().Be("/media/example/movie.mkv");
        announced[0].MediaKind.Should().Be(EncodingQueuedEvent.VideoKind);
    }

    [Fact]
    public void DispatchJob_EncoderOverload_AnnouncesTheEncode()
    {
        List<EncodingQueuedEvent> announced = Capture(
            dispatcher =>
                dispatcher.DispatchJob<VideoEncodeJob>(
                    Ulid.NewUlid(),
                    Ulid.NewUlid(),
                    "41",
                    "/media/example/episode.mkv"
                ),
            alreadyQueued: false
        );

        announced
            .Should()
            .ContainSingle()
            .Which.InputPath.Should()
            .Be("/media/example/episode.mkv");
    }

    [Fact]
    public void Dispatch_MusicEncodeJob_AnnouncesItsInputAsMusic()
    {
        MusicEncodeJob job = new() { InputFile = "/media/example/track.flac" };

        List<EncodingQueuedEvent> announced = Capture(
            dispatcher => dispatcher.Dispatch(job),
            alreadyQueued: false
        );

        announced
            .Should()
            .ContainSingle()
            .Which.MediaKind.Should()
            .Be(EncodingQueuedEvent.MusicKind);
    }

    [Fact]
    public void Dispatch_EncodeAlreadyQueued_AnnouncesNothing()
    {
        VideoEncodeJob job = new() { InputFile = "/media/example/movie.mkv" };

        List<EncodingQueuedEvent> announced = Capture(
            dispatcher => dispatcher.Dispatch(job, job.QueueName, job.Priority),
            alreadyQueued: true
        );

        announced.Should().BeEmpty();
    }

    [Fact]
    public void Dispatch_JobThatIsNoEncode_AnnouncesNothing()
    {
        List<EncodingQueuedEvent> announced = Capture(
            dispatcher => dispatcher.DispatchJob<FileRescanJob>(41, Ulid.NewUlid()),
            alreadyQueued: false
        );

        announced.Should().BeEmpty();
    }

    private static List<EncodingQueuedEvent> Capture(
        Action<MediaJobDispatcher> dispatch,
        bool alreadyQueued
    )
    {
        FieldInfo instance = typeof(EventBusProvider).GetField(
            "_instance",
            BindingFlags.NonPublic | BindingFlags.Static
        )!;
        IEventBus? previous = (IEventBus?)instance.GetValue(null);

        List<EncodingQueuedEvent> announced = [];
        Mock<IEventBus> bus = new();
        bus.Setup(b =>
                b.PublishAsync(It.IsAny<EncodingQueuedEvent>(), It.IsAny<CancellationToken>())
            )
            .Callback<EncodingQueuedEvent, CancellationToken>((e, _) => announced.Add(e))
            .Returns(Task.CompletedTask);
        EventBusProvider.Configure(bus.Object);

        Mock<IQueueContext> context = new();
        context.Setup(c => c.JobExists(It.IsAny<string>())).Returns(alreadyQueued);

        try
        {
            JobQueue queue = new(context.Object);
            dispatch(new(new QueueJobDispatcher(queue, NullLogger<QueueJobDispatcher>.Instance)));
        }
        finally
        {
            instance.SetValue(null, previous);
        }

        return announced;
    }
}
