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

using NoMercy.Problems;

namespace NoMercy.Pages.Dashboard.Actions;

/// <summary>The one text per retry outcome, shared by the dashboard row action and the old retry route.</summary>
public static class EncodeRetryExtensions
{
    public static string Message(this EncodeRetry outcome) =>
        outcome switch
        {
            EncodeRetry.NotFound => "Incomplete encode record not found",
            EncodeRetry.FolderInvalid => "Incomplete encode folder is invalid",
            EncodeRetry.FolderLibraryMissing => "Incomplete encode folder library was not found",
            EncodeRetry.MediaOutOfRange => "Incomplete encode media ID is out of range",
            EncodeRetry.VideoFileMissing => "Incomplete encode video file was not found",
            EncodeRetry.QueueStopped => "Encode queue is not running",
            _ => "Re-queued",
        };

    public static void ThrowUnlessQueued(this EncodeRetry outcome)
    {
        if (outcome == EncodeRetry.Queued)
            return;

        throw new ServerError(CodeOf(outcome), outcome.Message());
    }

    private static ProblemCode CodeOf(EncodeRetry outcome) =>
        outcome switch
        {
            EncodeRetry.NotFound => ProblemCatalogue.Content.NotFound,
            _ => ProblemCatalogue.Content.Conflict,
        };
}
