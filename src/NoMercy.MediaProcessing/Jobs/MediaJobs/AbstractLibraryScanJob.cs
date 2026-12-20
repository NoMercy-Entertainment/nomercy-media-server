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

using Microsoft.Extensions.Logging;
using NoMercy.Database;
using NoMercy.Encoder.Analysis;
using NoMercy.Events;
using NoMercy.MediaProcessing.Files.Parsing;
using NoMercy.MediaProcessing.Libraries;
using NoMercy.Storage;

namespace NoMercy.MediaProcessing.Jobs.MediaJobs;

/// <summary>A job that scans one library, or one of its folders, with a manager it builds for itself.</summary>
[Serializable]
public abstract class AbstractLibraryScanJob : AbstractMediaJob
{
    // Private fields, not [JsonIgnore] properties: SerializationHelper.Populate only
    // re-hydrates public members, so these survive the queue's rebuild-then-populate cycle.
    private readonly IMediaAnalyzer _mediaAnalyzer = null!;
    private readonly IFilenameParserPipeline _filenameParser = null!;

    protected AbstractLibraryScanJob() { }

    protected AbstractLibraryScanJob(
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

    // Null scans every folder; payloads queued before this property existed read back as null.
    public Ulid? FolderId { get; set; }

    public override string QueueName => "library";
    public override int Priority => 10;

    protected abstract Task Scan(LibraryManager libraryManager);

    public override async Task Handle()
    {
        await using MediaContext context = new();

        IEventBus? eventBus = EventBusProvider.IsConfigured switch
        {
            true => EventBusProvider.Current,
            false => null,
        };

        LibraryManager libraryManager = new(
            new LibraryRepository(context, StorageDriver),
            new JobDispatcher(),
            context,
            StorageDriver,
            StorageFactory,
            _mediaAnalyzer,
            _filenameParser,
            LoggerFactory.CreateLogger<LibraryManager>(),
            eventBus,
            PluginMediaSources
        );

        await Scan(libraryManager);
    }
}
