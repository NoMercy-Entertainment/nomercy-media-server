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
using NoMercy.Database.Models.Encoder;
using NoMercy.Database.Queries.Encoder;

namespace NoMercy.MediaProcessing.Jobs.MediaJobs;

public sealed class IncompleteEncodeRecorder
{
    /// <summary>
    /// Records a failed finish and counts it: stores the existing row's AttemptsMade + 1,
    /// or 1 for a new row. The queue row cannot give this total because the encode job
    /// resets its attempts on every phase advance. ClearAsync resets the count on success.
    /// </summary>
    public async Task RecordFailureAsync(
        MediaContext context,
        long mediaId,
        string folderId,
        string title,
        IReadOnlyList<string> missingKeys,
        string? lastError,
        CancellationToken ct
    )
    {
        int previousAttempts = await IncompleteEncodeQueries.PreviousAttemptsAsync(
            context: context,
            mediaId: mediaId,
            folderId: folderId,
            ct: ct
        );

        await RecordAsync(
            context: context,
            mediaId: mediaId,
            folderId: folderId,
            title: title,
            missingKeys: missingKeys,
            lastError: lastError,
            attemptsMade: previousAttempts + 1,
            ct: ct
        );
    }

    public async Task RecordAsync(
        MediaContext context,
        long mediaId,
        string folderId,
        string title,
        IReadOnlyList<string> missingKeys,
        string? lastError,
        int attemptsMade,
        CancellationToken ct
    )
    {
        IncompleteEncode attempt = new()
        {
            MediaId = mediaId,
            FolderId = folderId,
            Title = title,
            MissingRenditions = string.Join('\n', missingKeys),
            LastError = lastError,
            AttemptsMade = attemptsMade,
            FirstSeenAt = default,
            LastSeenAt = default,
        };
        await IncompleteEncodeEdits.RecordAsync(context, attempt, ct);
    }

    public Task ClearAsync(
        MediaContext context,
        long mediaId,
        string folderId,
        CancellationToken ct
    ) =>
        IncompleteEncodeEdits.RemoveForMediaAsync(
            context: context,
            mediaId: mediaId,
            folderId: folderId,
            ct: ct
        );
}
