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
using FluentAssertions;
using Moq;
using NoMercy.Database.Models.Queue;
using NoMercy.Pages.Dashboard;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Pages.Media;

/// <summary>A job start or end loads the running jobs slot again on every open jobs page.</summary>
[Trait("Category", "Unit")]
public sealed class JobsListChangeTests
{
    [Fact]
    public async Task A_job_start_or_end_tells_everyone_that_the_queue_jobs_changed()
    {
        Mock<IChangePublisher> publisher = new();

        await new JobsListChange(publisher.Object).JobListChanged();

        publisher.Verify(
            value =>
                value.ToEveryone(
                    It.Is<Change>(change =>
                        change.Changed != null
                        && change.Changed.SequenceEqual(new[] { nameof(QueueJob) })
                    )
                ),
            Times.Once
        );
        publisher.VerifyNoOtherCalls();
    }

    [Fact]
    public void The_running_slot_waits_on_the_queue_jobs_change()
    {
        MethodInfo running = typeof(JobsPageController).GetMethod(
            nameof(JobsPageController.Running)
        )!;

        running.GetCustomAttributes<UpdateOnAttribute<QueueJob>>().Should().ContainSingle();
    }
}
