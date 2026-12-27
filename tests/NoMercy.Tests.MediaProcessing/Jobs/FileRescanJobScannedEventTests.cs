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
using NoMercy.Events;
using NoMercy.Events.Library;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.Storage;
using NoMercy.Tests.MediaProcessing.Files;
using NoMercyQueue;

namespace NoMercy.Tests.MediaProcessing.Jobs;

// The scanned event is what starts auto-encode, so a re-read of unchanged files sends none.
[Collection("EventBusProvider")]
[Trait("Category", "Unit")]
public sealed class FileRescanJobScannedEventTests : IDisposable
{
    private static readonly FieldInfo BusField = typeof(EventBusProvider).GetField(
        "_instance",
        BindingFlags.NonPublic | BindingFlags.Static
    )!;

    private readonly object? _originalBus = BusField.GetValue(null);

    public void Dispose() => BusField.SetValue(null, _originalBus);

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 0)]
    public async Task Handle_AfterTheQueueRoundTrip_PublishesTheScannedEventUnlessSkipped(
        bool skip,
        int expected
    )
    {
        InMemoryEventBus bus = new();
        int scanned = 0;
        using IDisposable subscription = bus.Subscribe<MediaFilesScannedEvent>(
            (_, _) =>
            {
                scanned++;
                return Task.CompletedTask;
            }
        );
        EventBusProvider.Configure(bus);
        FileRescanJob job = new(
            Mock.Of<IStorageFactory>(),
            Mock.Of<IStorageDriver>(),
            NullLoggerFactory.Instance,
            Mock.Of<IMediaAnalyzer>(),
            TestFilenameParser.Default
        );
        SerializationHelper.Populate(
            SerializationHelper.Serialize(
                new FileRescanJob
                {
                    Id = 4242,
                    LibraryId = Ulid.NewUlid(),
                    SkipScannedEvent = skip,
                }
            ),
            job
        );

        await job.Handle();

        scanned.Should().Be(expected);
    }
}
