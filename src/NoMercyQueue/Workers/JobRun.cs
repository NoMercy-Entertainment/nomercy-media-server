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

using NoMercyQueue.Core.Models;
using NoMercyQueue.Core.Resources;

namespace NoMercyQueue.Workers;

/// <summary>One execution of a reserved job, from its start until its result is recorded.</summary>
internal sealed class JobRun(QueueJobModel job, ResourceLease? lease)
{
    private int _settled;

    public QueueJobModel Job => job;
    public ResourceLease? Lease => lease;
    public string JobType { get; set; } = "unknown";

    /// <summary>True for the first caller only: the run's own end or its total limit, never both.</summary>
    public bool TrySettle() => Interlocked.Exchange(ref _settled, 1) == 0;
}
