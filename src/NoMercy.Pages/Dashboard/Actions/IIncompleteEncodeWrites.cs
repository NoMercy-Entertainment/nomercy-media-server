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

namespace NoMercy.Pages.Dashboard.Actions;

/// <summary>Why a retry did not queue; the text is what the old route answers.</summary>
public enum EncodeRetry
{
    Queued,
    NotFound,
    FolderInvalid,
    FolderLibraryMissing,
    MediaOutOfRange,
    VideoFileMissing,
    QueueStopped,
}

public interface IIncompleteEncodeWrites
{
    /// <summary>False when no such record exists.</summary>
    Task<bool> Delete(int id, CancellationToken ct);

    /// <summary>Queues the encode again and removes the record when it queued.</summary>
    Task<EncodeRetry> Retry(int id, CancellationToken ct);
}
