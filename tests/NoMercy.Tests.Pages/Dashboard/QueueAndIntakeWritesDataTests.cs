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
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Queue;
using NoMercy.Database.Queries.Dashboard;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Admin;
using NoMercy.Pages.Dashboard.Forms;
using NoMercy.Problems;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class QueueAndIntakeWritesDataTests
{
    private static readonly CancellationToken Any = It.IsAny<CancellationToken>();

    private sealed class PausableEncoder : IEncoderQueueWrites
    {
        private bool _paused;

        public bool IsPaused() => _paused;

        public Task Pause(CancellationToken ct)
        {
            _paused = true;
            return Task.CompletedTask;
        }

        public Task Resume(CancellationToken ct)
        {
            _paused = false;
            return Task.CompletedTask;
        }
    }

    private sealed class StoredIntake : IIntakeWrites
    {
        private string? _folder;
        private bool _hasToken;

        public Task<IntakeState> State(CancellationToken cancellationToken) =>
            Task.FromResult(new IntakeState(_folder, _hasToken));

        public Task<WriteResult<string?>> SetDropFolder(
            string? path,
            CancellationToken cancellationToken
        )
        {
            _folder = path;
            return Task.FromResult(WriteResult<string?>.Done(path, "Drop folder saved"));
        }

        public Task<string> IssueToken(CancellationToken cancellationToken)
        {
            _hasToken = true;
            return Task.FromResult("fresh-token");
        }
    }

    private static string Json(object? value) => System.Text.Json.JsonSerializer.Serialize(value);

    private static JobsPageController Jobs(RecordingPublisher publisher) =>
        new(null!, null!, new PausableEncoder())
        {
            ControllerContext = DashboardPages.As(publisher, MediaPermissionKeys.TasksManage),
        };

    [Fact]
    public async Task PauseEncoder_ThePausedQueue_TheEncoderSlotOffersResumeAndQueueJobGoesOut()
    {
        RecordingPublisher publisher = new();
        JobsPageController page = Jobs(publisher);

        await page.PauseEncoder();

        Json(page.Encoder())
            .Should()
            .Contain("dashboard.jobs.resume_encoding")
            .And.NotContain("dashboard.jobs.pause_encoding");
        publisher.Sent<QueueJob>().Should().BeTrue();
    }

    [Fact]
    public async Task ResumeEncoder_AfterAPause_TheEncoderSlotOffersPauseAgainAndQueueJobGoesOut()
    {
        RecordingPublisher publisher = new();
        JobsPageController page = Jobs(publisher);
        await page.PauseEncoder();
        RecordingPublisher resumed = new();
        page.ControllerContext = DashboardPages.As(resumed, MediaPermissionKeys.TasksManage);

        await page.ResumeEncoder();

        Json(page.Encoder())
            .Should()
            .Contain("dashboard.jobs.pause_encoding")
            .And.NotContain("dashboard.jobs.resume_encoding");
        resumed.Sent<QueueJob>().Should().BeTrue();
    }

    [Fact]
    public async Task SetDropFolder_ANewPath_TheFolderFormShowsItAndIntakeStateGoesOut()
    {
        RecordingPublisher publisher = new();
        IntakePageController page = new(new StoredIntake())
        {
            ControllerContext = DashboardPages.As(publisher, MediaPermissionKeys.IntakeManage),
        };

        await page.SetDropFolder(new() { Path = "/media/drop-zone" });

        Json(await page.FolderForm()).Should().Contain("/media/drop-zone");
        publisher.Sent<IntakeState>().Should().BeTrue();
    }

    [Fact]
    public async Task Crop_OfAVideoFile_RunsThatFileAndTellsEveryoneTheVideoFileRowsChanged()
    {
        BudgetDatabase database = new(movies: 1, shows: 0);
        using MediaContext context = database.CreateDbContext();
        VideoFile stored = context.VideoFiles.OrderBy(file => file.Filename).First();
        string[] names =
        [
            .. context.VideoFiles.Select(file => file.Filename).OrderBy(name => name),
        ];
        Mock<IContentAnalysisRuns> runs = new();
        runs.Setup(value => value.Crop(stored.Id, Any))
            .ReturnsAsync(WriteResult<string>.Done("crop 1920:800", "Crop found"));
        RecordingPublisher publisher = new();
        ContentAnalysisPageController page = AnalysisPage(runs.Object, publisher, database);

        WriteAnswer answer = await page.Crop(new() { VideoFileId = stored.Id.ToString() });

        runs.Verify(value => value.Crop(stored.Id, Any), Times.Once);
        answer.Message!.Key.Should().Be("Crop found");
        DashboardPages.Column(await page.Files(null), "filename").Should().Equal(names);
        publisher.Sent<VideoFileRow>().Should().BeTrue();
    }

    [Fact]
    public async Task QueueIntro_OfASeason_QueuesThatSeasonAndTellsEveryoneTheVideoFileRowsChanged()
    {
        Mock<IContentAnalysisRuns> runs = new();
        runs.Setup(value => value.QueueIntro(4321, Any))
            .ReturnsAsync(WriteResult<string>.Done("queued", "Queued"));
        BudgetDatabase database = new(movies: 1, shows: 0);
        using MediaContext context = database.CreateDbContext();
        string[] names =
        [
            .. context.VideoFiles.Select(file => file.Filename).OrderBy(name => name),
        ];
        RecordingPublisher publisher = new();
        ContentAnalysisPageController page = AnalysisPage(runs.Object, publisher, database);

        WriteAnswer answer = await page.QueueIntro(new() { SeasonId = 4321 });

        runs.Verify(value => value.QueueIntro(4321, Any), Times.Once);
        answer.Message!.Key.Should().Be("Queued");
        DashboardPages.Column(await page.Files(null), "filename").Should().Equal(names);
        publisher.Sent<VideoFileRow>().Should().BeTrue();
    }

    private static ContentAnalysisPageController AnalysisPage(
        IContentAnalysisRuns runs,
        RecordingPublisher publisher,
        BudgetDatabase database
    ) =>
        new(new(database), runs, DashboardPages.Settings())
        {
            ControllerContext = DashboardPages.As(publisher, MediaPermissionKeys.AnalysisRun),
        };
}
