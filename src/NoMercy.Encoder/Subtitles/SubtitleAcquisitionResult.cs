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

namespace NoMercy.Encoder.Subtitles;

public enum SubtitleAcquisitionOutcome
{
    Acquired,
    Disabled,
    NoLanguagesWanted,
    NoCandidates,
    DownloadFailed,
    RateLimited,
    Cancelled,
    Failed,
}

/// <summary>What an acquisition run did, and the subtitles it produced (empty unless Acquired).</summary>
public sealed record SubtitleAcquisitionResult(
    SubtitleAcquisitionOutcome Outcome,
    IReadOnlyList<AcquiredSubtitle> Subtitles
)
{
    public static SubtitleAcquisitionResult Without(SubtitleAcquisitionOutcome outcome) =>
        new(outcome, []);
}
