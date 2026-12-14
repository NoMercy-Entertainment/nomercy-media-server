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

/// <summary>The on-demand content analysis probes the dashboard runs. Each answer is one line that says what was found.</summary>
public interface IContentAnalysisRuns
{
    /// <summary>Looks for letterbox bars in one video file.</summary>
    Task<WriteResult<string>> Crop(Ulid videoFileId, CancellationToken cancellationToken);

    /// <summary>Reads one bitmap subtitle stream of a video file into a text track.</summary>
    Task<WriteResult<string>> Ocr(
        Ulid videoFileId,
        int streamIndex,
        string language,
        CancellationToken cancellationToken
    );

    /// <summary>Writes a text track from the first audio stream of a video file.</summary>
    Task<WriteResult<string>> Transcribe(
        Ulid videoFileId,
        string language,
        bool translateToEnglish,
        CancellationToken cancellationToken
    );

    /// <summary>Queues the intro and credits analysis of a season.</summary>
    Task<WriteResult<string>> QueueIntro(int seasonId, CancellationToken cancellationToken);
}
