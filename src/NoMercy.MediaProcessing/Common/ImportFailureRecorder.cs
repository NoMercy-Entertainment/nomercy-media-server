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
using NoMercy.Database;
using NoMercy.Database.Queries.Libraries;

namespace NoMercy.MediaProcessing.Common;

/// <summary>Records the failed import, or counts another attempt of an unresolved import.</summary>
public static class ImportFailureRecorder
{
    public static Task RecordAsync(
        MediaContext context,
        string jobType,
        string filePath,
        Ulid? libraryId,
        string errorMessage
    ) =>
        ImportFailureEdits.RecordAsync(
            context: context,
            key: (jobType, filePath),
            details: (libraryId, errorMessage)
        );
}
