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

/// <summary>
/// What a job holds to report progress. It does nothing until the worker gives it a reporter,
/// so a job reports the same way when it runs by hand or in a test.
/// </summary>
public sealed class JobProgressHandle : IJobProgress
{
    private IJobProgress? _target;

    public void Use(IJobProgress progress) => _target = progress;

    public void Report(double percent, string? message = null) => _target?.Report(percent, message);

    public void ReportEncode(double percent, JobEncode encode, string? message = null) =>
        _target?.ReportEncode(percent, encode, message);

    /// <summary>Reports <paramref name="done"/> of <paramref name="total"/> items as a percent. An empty total reports nothing.</summary>
    public void ReportStep(int done, int total, string? message = null) =>
        _target?.ReportStep(done, total, message);
}
