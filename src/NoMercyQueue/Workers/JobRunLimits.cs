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

namespace NoMercyQueue.Workers;

/// <param name="DetachAfter">How long a worker stays with one job before the job runs on alone.</param>
/// <param name="FailAfter">How long one run may take in total before its job is failed. Null = no limit.</param>
/// <param name="DetachSlots">One slot per detached run, shared by every worker of the queue.</param>
public sealed record JobRunLimits(
    TimeSpan DetachAfter,
    TimeSpan? FailAfter,
    SemaphoreSlim DetachSlots
);
