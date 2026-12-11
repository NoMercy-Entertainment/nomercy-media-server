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

/// <summary>Keeps every percent a job reports, in report order.</summary>
internal sealed class RecordingJobProgress : IJobProgress
{
    private readonly ConcurrentQueue<double> _percents = new();

    public IReadOnlyList<double> Percents => _percents.ToList();

    public void Report(double percent, string? message = null) => _percents.Enqueue(percent);
}
