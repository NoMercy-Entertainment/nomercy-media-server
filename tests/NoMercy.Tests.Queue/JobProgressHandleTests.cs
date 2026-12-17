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

using FluentAssertions;
using NoMercyQueue.Core.Progress;
using Xunit;

namespace NoMercy.Tests.Queue;

[Trait("Category", "Unit")]
public sealed class JobProgressHandleTests
{
    private sealed class RecordingTarget : IJobProgress
    {
        public List<(double Percent, string? Message)> Reports { get; } = [];

        public void Report(double percent, string? message = null) =>
            Reports.Add((percent, message));
    }

    [Fact]
    public void Report_WithoutTarget_DoesNotThrow()
    {
        JobProgressHandle handle = new();

        Action act = () => handle.Report(40, "working");

        act.Should().NotThrow();
    }

    [Fact]
    public void Report_AfterUse_ForwardsPercentAndMessage()
    {
        RecordingTarget target = new();
        JobProgressHandle handle = new();
        handle.Use(target);

        handle.Report(40, "working");

        target.Reports.Should().Equal((40, "working"));
    }

    [Fact]
    public void ReportStep_HalfDone_ReportsFiftyPercent()
    {
        RecordingTarget target = new();
        JobProgressHandle handle = new();
        handle.Use(target);

        handle.ReportStep(2, 4, "track");

        target.Reports.Should().Equal((50, "track"));
    }

    [Fact]
    public void ReportStep_EmptyTotal_ReportsNothing()
    {
        RecordingTarget target = new();
        JobProgressHandle handle = new();
        handle.Use(target);

        handle.ReportStep(0, 0);

        target.Reports.Should().BeEmpty();
    }

    [Fact]
    public void ReportStep_DoneAboveTotal_ClampsToOneHundred()
    {
        RecordingTarget target = new();
        JobProgressHandle handle = new();
        handle.Use(target);

        handle.ReportStep(7, 5);

        target.Reports.Should().Equal((100, null));
    }

    private sealed class RecordingPublisher : IJobProgressPublisher
    {
        public List<JobProgress> Published { get; } = [];

        public void Publish(JobProgress progress) => Published.Add(progress);
    }

    [Fact]
    public void ReportStep_ThroughTheReporter_PublishesDoneOfTotalBesideThePercent()
    {
        RecordingPublisher publisher = new();
        JobProgressHandle handle = new();
        handle.Use(new JobProgressReporter(publisher, 7, "disc-rip"));

        handle.ReportStep(2, 4, "title");

        publisher
            .Published.Should()
            .Equal(
                new JobProgress(7, "disc-rip", JobState.Running, 50, "title", new JobStep(2, 4))
            );
    }

    [Fact]
    public void Report_ThroughTheReporter_PublishesNoStep()
    {
        RecordingPublisher publisher = new();
        new JobProgressReporter(publisher, 7, "library-scan").Report(40);

        publisher.Published.Single().Step.Should().BeNull();
    }
}
