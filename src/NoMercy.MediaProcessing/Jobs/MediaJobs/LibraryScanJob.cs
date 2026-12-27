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

// ---------------------------------------------------------------------------------------------------------------------
// Imports
// ---------------------------------------------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NoMercy.Database;
using NoMercy.Encoder.Analysis;
using NoMercy.Events;
using NoMercy.MediaProcessing.Files.Parsing;
using NoMercy.MediaProcessing.Libraries;
using NoMercy.Storage;

namespace NoMercy.MediaProcessing.Jobs.MediaJobs;

// ---------------------------------------------------------------------------------------------------------------------
// Code
// ---------------------------------------------------------------------------------------------------------------------
[Serializable]
public class LibraryScanJob : AbstractMediaJob
{
    public LibraryScanJob() { }

    public LibraryScanJob(
        IStorageFactory storageFactory,
        IStorageDriver storageDriver,
        ILoggerFactory loggerFactory,
        IMediaAnalyzer mediaAnalyzer,
        IFilenameParserPipeline filenameParser
    )
        : base(storageFactory, storageDriver, loggerFactory)
    {
        _mediaAnalyzer = mediaAnalyzer;
        _filenameParser = filenameParser;
    }

    // Private field, not a [JsonIgnore] public property — SerializationHelper.Populate
    // (Newtonsoft) only re-hydrates public members, so this survives the queue's
    // rebuild-then-populate cycle (see QueueWorker.ExecuteWithTransientRetry) untouched.
    private readonly IMediaAnalyzer _mediaAnalyzer = null!;
    private readonly IFilenameParserPipeline _filenameParser = null!;

    // Null scans every folder; payloads queued before this property existed read back as null.
    public Ulid? FolderId { get; set; }

    // UTC. Set by the startup scan to open only folders changed since then; null opens all.
    public DateTime? ChangedSince { get; set; }

    private LibraryAutoRefreshState _scanState = null!;

    public override string QueueName => "library";
    public override int Priority => 10;

    public override void InjectStorageServices(IServiceProvider serviceProvider)
    {
        base.InjectStorageServices(serviceProvider);
        _scanState = serviceProvider.GetRequiredService<LibraryAutoRefreshState>();
    }

    public override async Task Handle()
    {
        await using MediaContext context = new();
        JobDispatcher jobDispatcher = new();

        IEventBus? eventBus = EventBusProvider.IsConfigured ? EventBusProvider.Current : null;

        LibraryRepository libraryRepository = new(context, StorageDriver);
        LibraryManager libraryManager = new(
            libraryRepository,
            jobDispatcher,
            context,
            StorageDriver,
            StorageFactory,
            _mediaAnalyzer,
            _filenameParser,
            LoggerFactory.CreateLogger<LibraryManager>(),
            eventBus,
            PluginMediaSources
        );

        await ScanAsync(libraryManager, _scanState, TimeProvider.System);
    }

    // The next start counts from the start of this scan, so only a scan of all folders may move it.
    internal async Task ScanAsync(
        ILibraryManager libraryManager,
        LibraryAutoRefreshState scanState,
        TimeProvider clock
    )
    {
        DateTimeOffset startedAt = clock.GetUtcNow();
        bool isEveryFolderListed = await libraryManager.ProcessNewLibraryItems(
            LibraryId,
            FolderId,
            ChangedSince
        );
        if (isEveryFolderListed && FolderId is null)
            scanState.RecordCompleteScan(LibraryId, startedAt);
    }
}
