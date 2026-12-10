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

using System.Threading.Channels;
using NoMercyQueue.Core.Progress;

namespace NoMercy.Realtime.Jobs;

/// <summary>Holds job reports until the pump sends them. A full buffer drops the oldest report, so a job never waits.</summary>
public sealed class JobProgressChannel(RealtimeOptions options) : IJobProgressPublisher
{
    private readonly Channel<JobProgress> _reports = Channel.CreateBounded<JobProgress>(
        new BoundedChannelOptions(options.JobProgressBuffer)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
        }
    );

    public ChannelReader<JobProgress> Reader => _reports.Reader;

    public void Publish(JobProgress progress) => _reports.Writer.TryWrite(progress);
}
