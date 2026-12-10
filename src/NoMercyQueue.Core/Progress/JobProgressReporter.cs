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

public sealed class JobProgressReporter(IJobProgressPublisher publisher, int jobId, string kind)
    : IJobProgress
{
    public void Report(double percent, string? message = null) =>
        publisher.Publish(new(jobId, kind, JobState.Running, Math.Clamp(percent, 0, 100), message));
}
