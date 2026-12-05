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
using NoMercy.Events.Library;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercyQueue;
using NoMercyQueue.Core.Interfaces;
using MediaJobDispatcher = NoMercy.MediaProcessing.Jobs.JobDispatcher;
using QueueJobDispatcher = NoMercyQueue.JobDispatcher;

namespace NoMercy.Tests.MediaProcessing.Jobs;

/// <summary>
/// A library scan can bring new titles, so clients show "Scanning your libraries".
/// "Rescan files" only re-checks titles that already exist, so it announces nothing.
/// </summary>
[Collection("EventBusProvider")]
public class LibraryScanAnnouncementTests
{
    [Fact]
    public void A_library_scan_announces_itself_once()
    {
        Ulid libraryId = Ulid.NewUlid();

        List<LibraryScanQueuedEvent> announced = Capture(dispatcher =>
            dispatcher.DispatchJob<LibraryScanJob>(libraryId)
        );

        announced.Should().ContainSingle().Which.LibraryId.Should().Be(libraryId);
    }

    [Fact]
    public void A_file_rescan_of_a_known_title_announces_no_library_scan()
    {
        List<LibraryScanQueuedEvent> announced = Capture(dispatcher =>
            dispatcher.DispatchJob<FileRescanJob>(41, Ulid.NewUlid())
        );

        announced.Should().BeEmpty();
    }

    private static List<LibraryScanQueuedEvent> Capture(Action<MediaJobDispatcher> dispatch)
    {
        FieldInfo instance = typeof(EventBusProvider).GetField(
            "_instance",
            BindingFlags.NonPublic | BindingFlags.Static
        )!;
        IEventBus? previous = (IEventBus?)instance.GetValue(null);

        List<LibraryScanQueuedEvent> announced = [];
        Mock<IEventBus> bus = new();
        bus.Setup(b =>
                b.PublishAsync(It.IsAny<LibraryScanQueuedEvent>(), It.IsAny<CancellationToken>())
            )
            .Callback<LibraryScanQueuedEvent, CancellationToken>((e, _) => announced.Add(e))
            .Returns(Task.CompletedTask);
        EventBusProvider.Configure(bus.Object);

        try
        {
            JobQueue queue = new(new Mock<IQueueContext>().Object);
            dispatch(new(new QueueJobDispatcher(queue, NullLogger<QueueJobDispatcher>.Instance)));
        }
        finally
        {
            instance.SetValue(null, previous);
        }

        return announced;
    }
}
