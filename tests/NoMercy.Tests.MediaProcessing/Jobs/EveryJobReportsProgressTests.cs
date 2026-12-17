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

using System.Reflection;
using NoMercy.Data.Jobs;
using NoMercy.MediaProcessing.Jobs.MediaJobs;
using NoMercy.OpticalMedia.Rip;
using NoMercyQueue.Core.Interfaces;
using NoMercyQueue.Core.Progress;

namespace NoMercy.Tests.MediaProcessing.Jobs;

/// <summary>Background jobs report progress in one way: every queue job takes the one progress handle.</summary>
[Trait("Category", "Unit")]
public sealed class EveryJobReportsProgressTests
{
    private static readonly Assembly[] JobAssemblies =
    [
        typeof(MusicJob).Assembly,
        typeof(LibraryScanJob).Assembly,
        typeof(DiscRipJob).Assembly,
    ];

    [Fact]
    public void Every_queue_job_takes_the_one_progress_handle()
    {
        List<Type> jobs = JobAssemblies
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type =>
                type is { IsClass: true, IsAbstract: false }
                && typeof(IShouldQueue).IsAssignableFrom(type)
            )
            .ToList();

        jobs.Should().NotBeEmpty();
        string.Join(
                ", ",
                jobs.Where(job => !typeof(IReportsProgress).IsAssignableFrom(job))
                    .Select(job => job.Name)
                    .Order()
            )
            .Should()
            .BeEmpty("a job reports its percent through the progress handle, never its own way");
    }
}
