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

/// <summary>Scans every file of a library again.</summary>
[Serializable]
public class LibraryRescanJob : AbstractLibraryScanJob
{
    public LibraryRescanJob() { }

    public LibraryRescanJob(
        IStorageFactory storageFactory,
        IStorageDriver storageDriver,
        ILoggerFactory loggerFactory,
        IMediaAnalyzer mediaAnalyzer,
        IFilenameParserPipeline filenameParser
    )
        : base(storageFactory, storageDriver, loggerFactory, mediaAnalyzer, filenameParser) { }

    protected override Task Scan(LibraryManager libraryManager) =>
        libraryManager.ProcessLibrary(LibraryId, FolderId, Progress);
}
