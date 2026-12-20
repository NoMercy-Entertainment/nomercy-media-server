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

/// <summary>The progress of one running job. The worker gives it to a job that implements <see cref="IReportsProgress"/>.</summary>
public interface IJobProgress
{
    void Report(double percent, string? message = null);

    /// <summary>Reports the percent with the encode details beside it. A reporter that has no room for them reports the percent alone.</summary>
    void ReportEncode(double percent, JobEncode encode, string? message = null) =>
        Report(percent, message);

    /// <summary>Reports <paramref name="done"/> of <paramref name="total"/> items. An empty total reports nothing.</summary>
    void ReportStep(int done, int total, string? message = null)
    {
        if (new JobStep(done, total).Percent() is { } percent)
            Report(percent, message);
    }
}
