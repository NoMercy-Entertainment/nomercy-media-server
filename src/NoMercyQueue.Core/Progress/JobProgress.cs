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

namespace NoMercyQueue.Core.Progress;

/// <summary>The one shape every job reports in. Percent is 0 to 100 and Step is done of total, both raw.</summary>
public sealed record JobProgress(
    int JobId,
    string Kind,
    JobState State,
    double? Percent,
    string? Message,
    JobStep? Step = null,
    JobEncode? Encode = null
);
