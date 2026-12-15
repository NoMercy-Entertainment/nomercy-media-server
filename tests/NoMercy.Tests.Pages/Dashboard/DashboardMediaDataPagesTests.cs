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
using Newtonsoft.Json;
using NoMercy.Authorization;
using NoMercy.Database.Queries.Dashboard;
using NoMercy.Encoder.Distribution;
using NoMercy.Encoder.Errors;
using NoMercy.Kit.Own;
using NoMercy.NmSystem.Dto;
using NoMercy.OpticalMedia.Drives;
using NoMercy.OpticalMedia.Sources;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Admin;
using NoMercy.Pages.Dashboard.Encoding;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.Problems;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class DashboardMediaDataPagesTests
{
    private static readonly CancellationToken Any = It.IsAny<CancellationToken>();
    private const string DrivePath = "/dev/sr0";
    private static readonly BudgetDatabase Database = new(movies: 0, shows: 0);
    private static readonly Ulid PluginId = Ulid.NewUlid();

    private static Mock<IChangePublisher> Publisher()
    {
        Mock<IChangePublisher> publisher = new();
        publisher.Setup(value => value.ToEveryone(It.IsAny<Change>())).Returns(Task.CompletedTask);

        return publisher;
    }

    [Fact]
    public async Task TaskProgress_EncoderAdmin_ListsTheStoredSnapshot()
    {
        Mock<ITaskProgressStore> store = new();
        store
            .Setup(value => value.GetAll())
            .Returns([
                new("task-1", "worker-1", 42, 24, 1.5, "encode", 10, 20, 5, 100, DateTime.UtcNow),
            ]);
        DistributionPageController page = new(
            new(),
            store.Object,
            Mock.Of<IDistributionWrites>(),
            DashboardPages.Settings()
        )
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.EncoderAdmin),
        };

        NMDataTable? table = await page.TaskProgress(null);

        DashboardPages.Column(table, "task_id").Should().Equal("task-1");
    }

    [Fact]
    public async Task WorkerList_CallerWithoutTheEncoderAdminRight_GetsNoData()
    {
        DistributionPageController page = new(
            new(),
            Mock.Of<ITaskProgressStore>(),
            Mock.Of<IDistributionWrites>(),
            DashboardPages.Settings()
        )
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.EncoderManage),
        };

        (await page.WorkerList(null)).Should().BeNull();
    }

    private static Mock<IRecommendationInsight> Insight()
    {
        Mock<IRecommendationInsight> insight = new();
        insight
            .Setup(value => value.Diagnostics(Any))
            .ReturnsAsync(new RecommendationDiagnostics(["Anime"], 1, 2, 3, 4, 5, 6, [7, 8], 9));
        insight
            .Setup(value =>
                value.Detail(
                    It.IsAny<Guid>(),
                    "movie",
                    603,
                    It.IsAny<string>(),
                    It.IsAny<string>(),
                    Any
                )
            )
            .ReturnsAsync(
                new RecommendationDetail(
                    603,
                    "Made up",
                    null,
                    null,
                    null,
                    null,
                    "movie",
                    1999,
                    8.1,
                    ["Drama"],
                    [new(1, "Source")]
                )
            );

        return insight;
    }

    [Fact]
    public async Task Diagnostics_ServerStatusCaller_ListsTheCountsAsRawNumbers()
    {
        RecommendationDiagnosticsPageController page = new(Insight().Object)
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.ServerStatus),
        };

        NMDataTable? table = await page.Diagnostics(null);

        DashboardPages.Column(table, "value").Should().Contain(["1", "9", "Anime"]);
    }

    [Fact]
    public async Task Detail_KnownTitle_ListsTheFactsAndTheSources()
    {
        RecommendationDetailPageController page = new(
            Insight().Object,
            new Mock<IRecommendationAdds>().Object
        )
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.MediaRead),
        };
        NMDataTable? facts = await page.Detail("movie", 603, null);
        NMDataTable? sources = await page.BecauseYouHave("movie", 603, null);

        DashboardPages.Column(facts, "value").Should().Contain("Made up");
        DashboardPages.Column(sources, "title").Should().Equal("Source");
    }

    [Fact]
    public async Task Detail_UnknownType_IsRefusedAsMalformed()
    {
        RecommendationDetailPageController page = new(
            Insight().Object,
            new Mock<IRecommendationAdds>().Object
        )
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.MediaRead),
        };

        Func<Task> read = () => page.Detail("album", 1, null);

        (await read.Should().ThrowAsync<ServerError>())
            .Which.Message.Should()
            .Be(RecommendationDetailPageController.BadType);
    }

    private static ContentAnalysisPageController Analysis(
        Mock<IContentAnalysisRuns> runs,
        IChangePublisher publisher,
        params string[] rights
    ) =>
        new(new(Database), runs.Object, DashboardPages.Settings())
        {
            ControllerContext = DashboardPages.As(publisher, rights),
        };

    [Fact]
    public async Task Transcribe_ValidForm_RunsTheAnalysisAndTellsEveryone()
    {
        Ulid file = Ulid.NewUlid();
        Mock<IContentAnalysisRuns> runs = new();
        runs.Setup(value => value.Transcribe(file, "en", true, Any))
            .ReturnsAsync(WriteResult<string>.Done("1 cue", "Transcribed"));
        Mock<IChangePublisher> publisher = Publisher();
        ContentAnalysisPageController page = Analysis(
            runs,
            publisher.Object,
            MediaPermissionKeys.AnalysisRun
        );

        WriteAnswer answer = await page.Transcribe(
            new()
            {
                VideoFileId = file.ToString(),
                Language = "en",
                TranslateToEnglish = true,
            }
        );

        answer.Message!.Key.Should().Be("Transcribed");
        publisher.Verify(value => value.ToEveryone(It.IsAny<Change>()), Times.Once);
    }

    [Fact]
    public async Task Ocr_RefusedByTheWrite_ThrowsTheProblemAndTellsNobody()
    {
        Ulid file = Ulid.NewUlid();
        Mock<IContentAnalysisRuns> runs = new();
        runs.Setup(value => value.Ocr(file, 2, "en", Any))
            .ReturnsAsync(
                WriteResult<string>.Refused(WriteStatus.NotFound, "Video file not found")
            );
        Mock<IChangePublisher> publisher = Publisher();
        ContentAnalysisPageController page = Analysis(
            runs,
            publisher.Object,
            MediaPermissionKeys.AnalysisRun
        );

        Func<Task> run = () =>
            page.Ocr(
                new()
                {
                    VideoFileId = file.ToString(),
                    StreamIndex = 2,
                    Language = "en",
                }
            );

        await run.Should().ThrowAsync<ServerError>();
        publisher.Verify(value => value.ToEveryone(It.IsAny<Change>()), Times.Never);
    }

    [Fact]
    public void Forms_CallerWithoutTheAnalysisRight_GetsNoForms()
    {
        ContentAnalysisPageController page = Analysis(new(), Publisher().Object);

        page.Forms().Should().BeNull();
    }

    private static Mock<IDriveMonitor> OneDrive()
    {
        Mock<IDriveMonitor> monitor = new();
        monitor
            .Setup(value => value.GetDrives())
            .Returns([new(DrivePath, "DISC_ONE", true, OpticalDiscType.BluRay)]);

        return monitor;
    }

    [Fact]
    public async Task Drives_OpticalUser_ListsTheDriveWithoutTheTrayActions()
    {
        RipperPageController page = new(
            OneDrive().Object,
            Mock.Of<IRipperWrites>(),
            Mock.Of<IRipperDiscs>()
        )
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.OpticalUse),
        };

        NMDataTable? table = await page.Drives(null);

        DashboardPages.Column(table, "label").Should().Equal("DISC_ONE");
        table!.Rows![0].Actions!.Should().Equal(RipperPageController.Stop);
    }

    [Fact]
    public async Task Act_Stop_ReachesTheDiscPortAndTellsEveryone()
    {
        Mock<IRipperDiscs> discs = new();
        discs
            .Setup(value => value.Stop(DrivePath))
            .ReturnsAsync(WriteResult<string>.Done("s", "Playback stopped"));
        Mock<IChangePublisher> publisher = Publisher();
        RipperPageController page = new(OneDrive().Object, Mock.Of<IRipperWrites>(), discs.Object)
        {
            ControllerContext = DashboardPages.As(publisher.Object, MediaPermissionKeys.OpticalUse),
        };

        await page.Act(new() { RowId = $"drive_{DrivePath}", Action = RipperPageController.Stop });

        discs.Verify(value => value.Stop(DrivePath), Times.Once);
        publisher.Verify(value => value.ToEveryone(It.IsAny<Change>()), Times.Once);
    }

    [Fact]
    public async Task StartPlay_DriveAndTitle_ReachesThePlayPortWithTheTitleNumber()
    {
        Mock<IRipperDiscs> discs = new();
        discs
            .Setup(value =>
                value.Play(
                    DrivePath,
                    "3",
                    It.IsAny<string>(),
                    It.IsAny<AudioTrackSelection[]>(),
                    Any
                )
            )
            .ReturnsAsync(
                WriteResult<DiscPlayback>.Done(
                    new("s1", "/live/s1/playlist.m3u8", "q", "Q"),
                    "Playback started"
                )
            );
        RipperPageController page = new(OneDrive().Object, Mock.Of<IRipperWrites>(), discs.Object)
        {
            ControllerContext = DashboardPages.As(
                Publisher().Object,
                MediaPermissionKeys.OpticalUse
            ),
        };

        await page.StartPlay(new() { DrivePath = DrivePath, Title = "3" });

        discs.Verify(
            value =>
                value.Play(
                    DrivePath,
                    "3",
                    It.IsAny<string>(),
                    It.IsAny<AudioTrackSelection[]>(),
                    Any
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task ProbeTitle_DriveAndTitle_ReachesTheTitlePortAndNamesTheStreams()
    {
        Mock<IRipperDiscs> discs = new();
        discs
            .Setup(value => value.Title(DrivePath, 2, Any))
            .ReturnsAsync(
                WriteResult<DiscTitleDetail>.Done(
                    new(2, "Feature", 60, 1, 2, 3, 4, 5, true),
                    "Title probed"
                )
            );
        RipperPageController page = new(OneDrive().Object, Mock.Of<IRipperWrites>(), discs.Object)
        {
            ControllerContext = DashboardPages.As(
                Publisher().Object,
                MediaPermissionKeys.OpticalUse
            ),
        };

        WriteAnswer answer = await page.ProbeTitle(new() { DrivePath = DrivePath, Title = "2" });

        answer.Message!.Key.Should().Contain("{audio} audio").And.Contain("{chapters} chapters");
        JsonConvert
            .SerializeObject(answer.Message.Values)
            .Should()
            .Contain("\"audio\":2")
            .And.Contain("\"chapters\":4");
    }

    [Fact]
    public async Task Titles_CallerWithoutTheOpticalRight_GetsNoTable()
    {
        Mock<IRipperDiscs> discs = new();
        RipperPageController page = new(OneDrive().Object, Mock.Of<IRipperWrites>(), discs.Object)
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.TasksManage),
        };

        NMDataTable? table = await page.Titles(null);

        table.Should().BeNull();
        discs.Verify(value => value.Titles(Any), Times.Never);
    }

    [Fact]
    public async Task Act_OpenTray_RunsTheWriteAndTellsEveryone()
    {
        Mock<IRipperWrites> writes = new();
        writes
            .Setup(value => value.OpenTray(DrivePath))
            .Returns(WriteResult<string>.Done("ok", "Drive opened."));
        Mock<IChangePublisher> publisher = Publisher();
        RipperPageController page = new(OneDrive().Object, writes.Object, Mock.Of<IRipperDiscs>())
        {
            ControllerContext = DashboardPages.As(
                publisher.Object,
                MediaPermissionKeys.OpticalUse,
                MediaPermissionKeys.OpticalManage
            ),
        };

        await page.Act(new() { RowId = $"drive_{DrivePath}", Action = RipperPageController.Open });

        writes.Verify(value => value.OpenTray(DrivePath), Times.Once);
        publisher.Verify(value => value.ToEveryone(It.IsAny<Change>()), Times.Once);
    }

    [Fact]
    public async Task StartRip_NoLibrary_IsRefusedBeforeTheWrite()
    {
        Mock<IRipperWrites> writes = new();
        RipperPageController page = new(OneDrive().Object, writes.Object, Mock.Of<IRipperDiscs>())
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.OpticalManage),
        };

        Func<Task> start = () => page.StartRip(new() { DrivePath = DrivePath, Titles = "1,2" });

        await start.Should().ThrowAsync<Exception>();
        writes.Verify(value => value.Rip(It.IsAny<RipChoice>(), Any), Times.Never);
    }

    private static PluginInfo Installed(string version) =>
        new()
        {
            Id = PluginId,
            Name = "Made Up",
            Description = "made up",
            Version = Version.Parse(version),
            Status = PluginStatus.Active,
        };

    private static PluginShowPageController Show(
        Mock<IPluginManager> manager,
        IChangePublisher publisher,
        Mock<IPluginGrantWrites>? grants = null,
        string right = MediaPermissionKeys.PluginsManage
    )
    {
        Mock<IPluginRepository> repository = new();
        repository
            .Setup(value => value.GetAvailablePlugins())
            .Returns([
                new()
                {
                    Id = PluginId,
                    Name = "Made Up",
                    Description = "made up",
                    Versions =
                    [
                        new() { Version = "1.0.0", DownloadUrl = "https://example.invalid/a" },
                        new() { Version = "1.2.0", DownloadUrl = "https://example.invalid/b" },
                    ],
                },
            ]);
        Mock<IPluginRequestSource> requests = new();
        requests
            .Setup(value => value.For(PluginId))
            .Returns([new("network", "example.invalid", "sync")]);

        Mock<IPluginGrantWrites> held = grants ?? new();
        held.Setup(value => value.Held(PluginId)).Returns([]);

        return new(
            manager.Object,
            repository.Object,
            requests.Object,
            held.Object,
            Mock.Of<IPluginWrites>(),
            Mock.Of<IPluginInstallWrites>()
        )
        {
            ControllerContext = DashboardPages.As(publisher, right),
        };
    }

    private static Mock<IPluginManager> Manager()
    {
        Mock<IPluginManager> manager = new();
        manager.Setup(value => value.GetInstalledPlugins()).Returns([Installed("1.0.0")]);

        return manager;
    }

    [Fact]
    public async Task Updates_InstalledOneDotZero_ListsOnlyTheNewerVersion()
    {
        PluginShowPageController page = Show(Manager(), Publisher().Object);

        NMDataTable? table = await page.Updates(PluginId.ToString(), null);

        DashboardPages.Column(table, "version").Should().Equal("1.2.0");
    }

    [Fact]
    public async Task Grants_PluginWithAnOpenAsk_ListsTheAsk()
    {
        PluginShowPageController page = Show(Manager(), Publisher().Object);

        NMDataTable? table = await page.Grants(PluginId.ToString(), null);

        DashboardPages.Column(table, "reason").Should().Equal("sync");
    }

    [Fact]
    public async Task Act_Revoke_ReachesTheGrantWriteAndTellsEveryone()
    {
        Mock<IPluginGrantWrites> grants = new();
        grants
            .Setup(value => value.Revoke(PluginId, "network", "example.invalid", Any))
            .ReturnsAsync(new PluginWrite<bool>(PluginWriteStatus.Done, "ok", false));
        Mock<IChangePublisher> publisher = Publisher();
        PluginShowPageController page = Show(Manager(), publisher.Object, grants);

        await page.Act(
            new()
            {
                RowId = $"grant_{PluginId}|network|example.invalid",
                Action = PluginShowPageController.Revoke,
            }
        );

        grants.Verify(
            value => value.Revoke(PluginId, "network", "example.invalid", Any),
            Times.Once
        );
        publisher.Verify(value => value.ToEveryone(It.IsAny<Change>()), Times.Once);
    }

    [Fact]
    public async Task AddToLibrary_MovieWithALibrary_ReachesTheAddPortAndTellsEveryone()
    {
        Ulid library = Ulid.NewUlid();
        Mock<IRecommendationAdds> adds = new();
        adds.Setup(value => value.Add("movie", 603, library, Any))
            .ReturnsAsync(WriteResult<string>.Done("Films", "Adding Films in the background"));
        Mock<IChangePublisher> publisher = Publisher();
        RecommendationDetailPageController page = new(Insight().Object, adds.Object)
        {
            ControllerContext = DashboardPages.As(
                publisher.Object,
                MediaPermissionKeys.MoviesManage
            ),
        };

        await page.AddToLibrary(
            new()
            {
                Type = "movie",
                Id = "603",
                LibraryId = library.ToString(),
            }
        );

        adds.Verify(value => value.Add("movie", 603, library, Any), Times.Once);
        publisher.Verify(value => value.ToEveryone(It.IsAny<Change>()), Times.Once);
    }

    [Fact]
    public async Task AddToLibrary_ShowWithOnlyTheMovieRight_IsRefusedBeforeTheWrite()
    {
        Mock<IRecommendationAdds> adds = new();
        RecommendationDetailPageController page = new(Insight().Object, adds.Object)
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.MoviesManage),
        };

        Func<Task> add = () => page.AddToLibrary(new() { Type = "tv", Id = "1399" });

        await add.Should().ThrowAsync<ServerError>();
        adds.Verify(
            value => value.Add(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<Ulid?>(), Any),
            Times.Never
        );
    }

    [Fact]
    public async Task Act_WithoutThePluginsManageRight_IsRefusedBeforeTheWrite()
    {
        Mock<IPluginGrantWrites> grants = new();
        PluginShowPageController page = Show(
            Manager(),
            Publisher().Object,
            grants,
            MediaPermissionKeys.TasksManage
        );

        Func<Task> act = () =>
            page.Act(
                new()
                {
                    RowId = $"grant_{PluginId}|network|x",
                    Action = PluginShowPageController.Revoke,
                }
            );

        await act.Should().ThrowAsync<ServerError>();
        grants.Verify(
            value => value.Revoke(It.IsAny<Ulid>(), It.IsAny<string?>(), It.IsAny<string?>(), Any),
            Times.Never
        );
    }

    [Fact]
    public async Task Disable_InstalledPlugin_DisablesItAndTellsEveryone()
    {
        Mock<IPluginManager> manager = Manager();
        Mock<IChangePublisher> publisher = Publisher();
        PluginShowPageController page = Show(manager, publisher.Object);

        await page.Disable(new() { Id = PluginId.ToString() });

        manager.Verify(value => value.DisablePluginAsync(PluginId, Any), Times.Once);
        publisher.Verify(value => value.ToEveryone(It.IsAny<Change>()), Times.Once);
    }

    [Fact]
    public async Task Details_UnknownPlugin_IsNotFound()
    {
        PluginShowPageController page = Show(Manager(), Publisher().Object);

        Func<Task> read = () => page.Details(Ulid.NewUlid().ToString(), null);

        (await read.Should().ThrowAsync<ServerError>())
            .Which.Message.Should()
            .Be(PluginShowPageController.Missing);
    }

    [Fact]
    public async Task Uninstall_KeepDataOff_UninstallsWithoutKeepingDataAndTellsEveryone()
    {
        Mock<IPluginManager> manager = Manager();
        Mock<IChangePublisher> publisher = Publisher();
        PluginShowPageController page = Show(manager, publisher.Object);

        await page.Uninstall(new() { Id = PluginId.ToString(), KeepData = false });

        manager.Verify(value => value.UninstallPluginAsync(PluginId, false, Any), Times.Once);
        publisher.Verify(value => value.ToEveryone(It.IsAny<Change>()), Times.Once);
    }

    [Fact]
    public async Task Act_CancelJob_CancelsTheJobAndTellsEveryone()
    {
        Mock<IEncodingQueueWrites> writes = new();
        writes.Setup(value => value.Cancel(7, Any)).ReturnsAsync(true);
        Mock<IChangePublisher> publisher = Publisher();
        EncodingPageController page = new(null!, DashboardPages.Settings(), writes.Object)
        {
            ControllerContext = DashboardPages.As(
                publisher.Object,
                MediaPermissionKeys.TasksManage
            ),
        };

        await page.Act(new() { RowId = "job_7", Action = EncodingPageController.Cancel });

        writes.Verify(value => value.Cancel(7, Any), Times.Once);
        publisher.Verify(value => value.ToEveryone(It.IsAny<Change>()), Times.Once);
    }

    [Fact]
    public async Task Run_Benchmark_CalibratesAndTellsEveryone()
    {
        Mock<NoMercy.Encoder.Hardware.IHardwareBenchmark> benchmark = new();
        Mock<IChangePublisher> publisher = Publisher();
        HardwarePageController page = new(benchmark.Object, DashboardPages.Settings())
        {
            ControllerContext = DashboardPages.As(
                publisher.Object,
                MediaPermissionKeys.EncoderAdmin
            ),
        };

        WriteAnswer answer = await page.Run();

        answer.Message!.Key.Should().Be(HardwarePageController.Finished);
        benchmark.Verify(value => value.CalibrateAsync(Any), Times.Once);
    }

    [Fact]
    public async Task Act_CancelUnknownJob_IsNotFound()
    {
        Mock<IEncodingQueueWrites> writes = new();
        writes.Setup(value => value.Cancel(8, Any)).ReturnsAsync(false);
        EncodingPageController page = new(null!, DashboardPages.Settings(), writes.Object)
        {
            ControllerContext = DashboardPages.As(MediaPermissionKeys.TasksManage),
        };

        Func<Task> cancel = () =>
            page.Act(new() { RowId = "job_8", Action = EncodingPageController.Cancel });

        await cancel.Should().ThrowAsync<ServerError>();
    }

    private static EncoderProfilesPageController Profiles(
        Mock<IEncoderProfileAdds> adds,
        IChangePublisher publisher,
        params string[] rights
    ) =>
        new(null!, DashboardPages.Settings(), new Mock<IEncoderProfileWrites>().Object, adds.Object)
        {
            ControllerContext = DashboardPages.As(publisher, rights),
        };

    [Fact]
    public async Task Act_CloneProfile_ReachesTheClonePortWithTheNameAndTellsEveryone()
    {
        Ulid parent = Ulid.NewUlid();
        Mock<IEncoderProfileAdds> adds = new();
        adds.Setup(value => value.Clone(parent, "Copy", null, Any))
            .ReturnsAsync(WriteResult<Ulid>.Done(Ulid.NewUlid(), "Profile cloned"));
        Mock<IChangePublisher> publisher = Publisher();

        await Profiles(adds, publisher.Object, MediaPermissionKeys.EncoderManage)
            .Act(
                new()
                {
                    RowId = $"profile_{parent}",
                    Action = EncoderProfilesPageController.Clone,
                    Value = "Copy",
                }
            );

        adds.Verify(value => value.Clone(parent, "Copy", null, Any), Times.Once);
        publisher.Verify(value => value.ToEveryone(It.IsAny<Change>()), Times.Once);
    }

    [Fact]
    public async Task Create_NamedProfile_ReachesTheCreatePortWithTheFormFields()
    {
        Mock<IEncoderProfileAdds> adds = new();
        adds.Setup(value => value.Create(It.IsAny<NewEncoderProfile>(), It.IsAny<Guid>(), Any))
            .ReturnsAsync(WriteResult<Ulid>.Done(Ulid.NewUlid(), "Profile created"));

        await Profiles(adds, Publisher().Object, MediaPermissionKeys.EncoderManage)
            .Create(
                new()
                {
                    Name = "Made up",
                    ProfileJson = "{}",
                    Tags = "tv",
                }
            );

        adds.Verify(
            value =>
                value.Create(
                    It.Is<NewEncoderProfile>(profile =>
                        profile.Name == "Made up"
                        && profile.Tags == "tv"
                        && profile.ParentId == null
                    ),
                    It.IsAny<Guid>(),
                    Any
                ),
            Times.Once
        );
    }

    [Fact]
    public async Task Import_UnsignedProfile_ReachesTheImportPortWithTheTrustChoice()
    {
        Mock<IEncoderProfileAdds> adds = new();
        adds.Setup(value => value.Import("{}", null, true, It.IsAny<Guid>(), Any))
            .ReturnsAsync(WriteResult<Ulid>.Done(Ulid.NewUlid(), "Imported Made up"));

        await Profiles(adds, Publisher().Object, MediaPermissionKeys.EncoderManage)
            .Import(new() { ProfileJson = "{}", TrustUnsigned = true });

        adds.Verify(value => value.Import("{}", null, true, It.IsAny<Guid>(), Any), Times.Once);
    }

    [Fact]
    public async Task Validate_InvalidProfile_AnswersWithTheFirstProblem()
    {
        Mock<IEncoderProfileAdds> adds = new();
        adds.Setup(value => value.Validate("{"))
            .Returns(
                ValidationEnvelope.FromRules([
                    new(
                        "rule",
                        EncoderRuleSeverity.Error,
                        "profile_json",
                        "Broken made up",
                        "Fix it"
                    ),
                ])
            );

        WriteAnswer answer = await Profiles(
                adds,
                Publisher().Object,
                MediaPermissionKeys.EncoderManage
            )
            .Validate(new() { ProfileJson = "{" });

        answer.Message!.Key.Should().Be("Broken made up");
    }

    [Fact]
    public void Forms_CallerWithoutTheEncoderManageRight_GetsNoForms()
    {
        EncoderProfilesPageController page = Profiles(
            new(),
            Publisher().Object,
            MediaPermissionKeys.MediaRead
        );

        page.Forms().Should().BeNull();
    }
}
