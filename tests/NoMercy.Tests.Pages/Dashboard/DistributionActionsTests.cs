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
using Moq;
using NoMercy.Authorization;
using NoMercy.Encoder.Distribution;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Encoding;
using NoMercy.Problems;
using NoMercy.Rune;
using Xunit;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class DistributionActionsTests
{
    private const string WorkerId = "worker-1";

    private static DistributionPageController PageOf(
        Mock<IDistributionWrites> writes,
        IChangePublisher publisher,
        params string[] rights
    ) =>
        new(new(), Mock.Of<ITaskProgressStore>(), writes.Object, DashboardPages.Settings())
        {
            ControllerContext = DashboardPages.As(publisher, rights),
        };

    [Fact]
    public async Task Act_Unregister_ReachesTheWriteAndTellsEveryone()
    {
        Mock<IDistributionWrites> writes = new();
        writes
            .Setup(value => value.Unregister(WorkerId))
            .Returns(WriteResult<string>.Done(WorkerId, "Worker unregistered"));
        Mock<IChangePublisher> publisher = new();
        DistributionPageController page = PageOf(writes, publisher.Object, MediaPermissionKeys.EncoderAdmin);

        await page.Act(new() { RowId = $"worker_{WorkerId}", Action = DistributionPageController.Unregister });

        writes.Verify(value => value.Unregister(WorkerId), Times.Once);
        publisher.Verify(value => value.ToEveryone(It.IsAny<Change>()), Times.Once);
    }

    [Fact]
    public async Task Act_UnregisterWithoutTheEncoderAdminRight_IsRefusedBeforeTheWrite()
    {
        Mock<IDistributionWrites> writes = new();
        DistributionPageController page = PageOf(writes, Mock.Of<IChangePublisher>(), MediaPermissionKeys.EncoderManage);

        Func<Task> act = () =>
            page.Act(new() { RowId = $"worker_{WorkerId}", Action = DistributionPageController.Unregister });

        (await act.Should().ThrowAsync<ServerError>()).Which.Code.Should().Be(ProblemCatalogue.Auth.Forbidden);
        writes.Verify(value => value.Unregister(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task DispatchTasks_LinesOfIdAndPath_ReachTheWriteAsChoices()
    {
        Mock<IDistributionWrites> writes = new();
        IReadOnlyList<DispatchChoice>? sent = null;
        writes
            .Setup(value => value.Dispatch(It.IsAny<IReadOnlyList<DispatchChoice>>(), It.IsAny<CancellationToken>()))
            .Callback<IReadOnlyList<DispatchChoice>, CancellationToken>((tasks, _) => sent = tasks)
            .ReturnsAsync(WriteResult<DispatchSummary>.Done(new(2, true, []), "Tasks dispatched"));
        DistributionPageController page = PageOf(writes, Mock.Of<IChangePublisher>(), MediaPermissionKeys.EncoderAdmin);

        await page.DispatchTasks(new() { Tasks = "task-a|/out/a.mp4\n/out/b.mp4" });

        sent.Should().Equal(new DispatchChoice("/out/a.mp4", "task-a"), new DispatchChoice("/out/b.mp4"));
    }

    [Fact]
    public async Task DistributionWrites_NoTasks_IsABadRequest()
    {
        DistributionWrites writes = new(new(), Mock.Of<IWorkerDispatcher>(), new());

        WriteResult<DispatchSummary> result = await writes.Dispatch([], CancellationToken.None);

        result.Status.Should().Be(WriteStatus.BadRequest);
    }

    [Fact]
    public void DistributionWrites_UnknownWorker_IsNotFound()
    {
        DistributionWrites writes = new(new(), Mock.Of<IWorkerDispatcher>(), new());

        writes.Unregister(WorkerId).Status.Should().Be(WriteStatus.NotFound);
    }
}
