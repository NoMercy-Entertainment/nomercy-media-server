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
using NoMercy.Encoder.Analysis;
using NoMercy.MediaProcessing.Files.Parsing;
using NoMercy.MediaProcessing.Libraries;
using NoMercy.Storage;

namespace NoMercy.MediaProcessing.Jobs.MediaJobs;

/// <summary>Scans a library for items it does not know yet.</summary>
[Serializable]
public class LibraryScanJob : AbstractLibraryScanJob
{
    public LibraryScanJob() { }

    public LibraryScanJob(
        IStorageFactory storageFactory,
        IStorageDriver storageDriver,
        ILoggerFactory loggerFactory,
        IMediaAnalyzer mediaAnalyzer,
        IFilenameParserPipeline filenameParser
    )
        : base(storageFactory, storageDriver, loggerFactory, mediaAnalyzer, filenameParser) { }

    // Set by the startup scan: open only folders whose names the library does not know.
    // Payloads queued before this property existed read back as false, the full scan.
    public bool NewItemsOnly { get; set; }

    protected override Task Scan(LibraryManager libraryManager) =>
        libraryManager.ProcessNewLibraryItems(LibraryId, FolderId, Progress, NewItemsOnly);
}
