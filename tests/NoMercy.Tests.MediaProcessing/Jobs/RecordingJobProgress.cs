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

using System.Collections.Concurrent;
using NoMercyQueue.Core.Progress;

namespace NoMercy.Tests.MediaProcessing.Jobs;

/// <summary>Keeps every percent a job reports, in report order, and the encode details that came with it.</summary>
internal sealed class RecordingJobProgress : IJobProgress
{
    private readonly ConcurrentQueue<double> _percents = new();
    private readonly ConcurrentQueue<JobEncode> _encodes = new();

    public IReadOnlyList<double> Percents => _percents.ToList();

    public IReadOnlyList<JobEncode> Encodes => _encodes.ToList();

    public void Report(double percent, string? message = null) => _percents.Enqueue(percent);

    public void ReportEncode(double percent, JobEncode encode, string? message = null)
    {
        _percents.Enqueue(percent);
        _encodes.Enqueue(encode);
    }
}
