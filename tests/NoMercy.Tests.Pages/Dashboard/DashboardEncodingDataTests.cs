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
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using NoMercy.Authorization;
using NoMercy.Database;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Queue;
using NoMercy.Database.Queries.Dashboard;
using NoMercy.Database.Queries.Jobs;
using NoMercy.Encoder.Codecs;
using NoMercy.Encoder.Hardware;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Encoding;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class DashboardEncodingDataTests : IDisposable
{
    private static readonly DateTime Made = new(2026, 12, 10, 20, 0, 0, DateTimeKind.Utc);
    private static readonly Ulid BuiltIn = Ulid.NewUlid();
    private static readonly Ulid Bravo = Ulid.NewUlid();
    private static readonly Ulid Zulu = Ulid.NewUlid();

    private static readonly BudgetDatabase Database = new(movies: 0, shows: 0, extra: context =>
        context.EncodingPresets.AddRange(
            Preset(Zulu, "Zulu", "slow, archive", false),
            Preset(BuiltIn, "Alpha", "hd, fast", true),
            Preset(Bravo, "Bravo", "hd", false)
        )
    );

    private readonly SqliteConnection _queueConnection = new("DataSource=:memory:");
    private readonly DbContextOptions<QueueContext> _queueOptions;

    public DashboardEncodingDataTests()
    {
        _queueConnection.Open();
        _queueOptions = new DbContextOptionsBuilder<QueueContext>()
            .UseSqlite(_queueConnection)
            .Options;
        using QueueContext context = new(_queueOptions);
        context.Database.EnsureCreated();
    }

    public void Dispose() => _queueConnection.Dispose();

    private static EncodingPreset Preset(Ulid id, string name, string tags, bool builtIn) =>
        new()
        {
            Id = id,
            Name = name,
            Description = $"{name} description",
            Author = $"{name} author",
            Tags = tags,
            ProfileJson = "{}",
            IsBuiltIn = builtIn,
            Source = "db",
        };

    private int Job(string queue, int priority, bool running)
    {
        using QueueContext context = new(_queueOptions);
        QueueJob job = new()
        {
            Queue = queue,
            Payload = "{}",
            Priority = priority,
            Attempts = 2,
            AvailableAt = Made,
            CreatedAt = Made,
        };
        if (running)
            job.ReservedAt = Made;

        context.QueueJobs.Add(job);
        context.SaveChanges();
        return job.Id;
    }

    private EncodingPageController QueuePage(params string[] rights)
    {
        Mock<IDbContextFactory<QueueContext>> factory = new();
        factory
            .Setup(f => f.CreateDbContextAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new(_queueOptions));

        return new(
            new JobQueries(factory.Object),
            DashboardPages.Settings(),
            Mock.Of<IEncodingQueueWrites>()
        )
        {
            ControllerContext = DashboardPages.As(rights),
        };
    }

    private static EncoderProfilesPageController ProfilesPage(params string[] rights) =>
        new(
            new(Database),
            DashboardPages.Settings(),
            Mock.Of<IEncoderProfileWrites>(),
            Mock.Of<IEncoderProfileAdds>()
        )
        {
            ControllerContext = DashboardPages.As(rights),
        };

    private static EncoderProfileEditPageController EditPage(
        IEncoderProfileForms forms,
        params string[] rights
    ) => new(new(Database), forms) { ControllerContext = DashboardPages.As(rights) };

    private static HardwarePageController HardwarePage(
        Mock<IHardwareBenchmark> benchmark,
        params string[] rights
    ) =>
        new(benchmark.Object, DashboardPages.Settings())
        {
            ControllerContext = DashboardPages.As(rights),
        };

    [Fact]
    public async Task Queue_TasksManageRight_ListsEncoderJobsRunningFirstAndSkipsOtherQueues()
    {
        int idle = Job("encoder", 1, false);
        int running = Job("encoder", 0, true);
        int urgent = Job("encoder_gpu", 5, false);
        Job("library", 9, false);

        NMDataTable? table = await QueuePage(MediaPermissionKeys.TasksManage).Queue(null);

        DashboardPages.Ids(table).Should().Equal($"job_{running}", $"job_{urgent}", $"job_{idle}");
        DashboardSlotReads
            .ById(table, "status")
            .Should()
            .Equal(
                new Dictionary<string, string>
                {
                    [$"job_{running}"] = "running",
                    [$"job_{urgent}"] = "pending",
                    [$"job_{idle}"] = "pending",
                }
            );
        DashboardSlotReads
            .ById(table, "priority")
            .Should()
            .Equal(
                new Dictionary<string, string>
                {
                    [$"job_{running}"] = "0",
                    [$"job_{urgent}"] = "5",
                    [$"job_{idle}"] = "1",
                }
            );
        DashboardPages.Cell(table!, 0, "attempts").Should().Be("2");
        DashboardPages.Cell(table!, 0, "created_at").Should().Be("2026-12-10T20:00:00.0000000Z");
    }

    [Fact]
    public async Task Queue_NoTasksManageRight_ReturnsNothing()
    {
        Job("encoder", 1, false);

        (await QueuePage().Queue(null)).Should().BeNull();
    }

    [Fact]
    public async Task Profiles_EncoderManageRight_ListsTheProfilesByNameWithTheirFlags()
    {
        NMDataTable? table = await ProfilesPage(MediaPermissionKeys.EncoderManage).Profiles(null);

        DashboardPages
            .Ids(table)
            .Should()
            .Equal($"profile_{BuiltIn}", $"profile_{Bravo}", $"profile_{Zulu}");
        DashboardSlotReads
            .ById(table, "built_in")
            .Should()
            .Equal(
                new Dictionary<string, string>
                {
                    [$"profile_{BuiltIn}"] = "true",
                    [$"profile_{Bravo}"] = "false",
                    [$"profile_{Zulu}"] = "false",
                }
            );
        DashboardSlotReads
            .ById(table, "tags")
            .Should()
            .Equal(
                new Dictionary<string, string>
                {
                    [$"profile_{BuiltIn}"] = "hd, fast",
                    [$"profile_{Bravo}"] = "hd",
                    [$"profile_{Zulu}"] = "slow, archive",
                }
            );
    }

    [Fact]
    public async Task Profiles_TagInTheRequest_KeepsOnlyTheProfilesWithThatTag()
    {
        NMDataTable? table = await ProfilesPage(MediaPermissionKeys.EncoderManage)
            .Profiles(new() { Tag = "ARCHIVE" });

        DashboardPages.Ids(table).Should().Equal($"profile_{Zulu}");
        DashboardPages.Cell(table!, 0, "name").Should().Be("Zulu");
        DashboardPages.Cell(table!, 0, "author").Should().Be("Zulu author");
        DashboardPages.Cell(table!, 0, "description").Should().Be("Zulu description");
    }

    [Fact]
    public async Task Profiles_NoEncoderManageRight_ReturnsNothing()
    {
        (await ProfilesPage().Profiles(null)).Should().BeNull();
    }

    [Fact]
    public async Task Form_EncoderManageRight_ShowsTheStoredFieldsAndTheEffectiveSections()
    {
        Mock<IEncoderProfileForms> forms = new();
        forms
            .Setup(f => f.Sections(Bravo, It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                IEncoderProfileForms.SectionNames.ToDictionary(
                    name => name,
                    name => $"{{\"{name}\":1}}"
                )
            );

        NMContainer? form = await EditPage(forms.Object, MediaPermissionKeys.EncoderManage)
            .Form(Bravo.ToString());

        DashboardSlotReads
            .FieldValues(form)
            .Should()
            .Equal(
                new Dictionary<string, string>
                {
                    ["id"] = Bravo.ToString(),
                    ["name"] = "Bravo",
                    ["description"] = "Bravo description",
                    ["author"] = "Bravo author",
                    ["tags"] = "hd",
                    ["video"] = "{\"Video\":1}",
                    ["audio"] = "{\"Audio\":1}",
                    ["subtitles"] = "{\"Subtitles\":1}",
                    ["ladder"] = "{\"Ladder\":1}",
                    ["hls_derivatives"] = "{\"HlsDerivatives\":1}",
                    ["subtitle_acquisition"] = "{\"SubtitleAcquisition\":1}",
                }
            );
    }

    [Fact]
    public async Task Form_ProfileWithoutSections_ReturnsNothing()
    {
        Mock<IEncoderProfileForms> forms = new();

        NMContainer? form = await EditPage(forms.Object, MediaPermissionKeys.EncoderManage)
            .Form(Bravo.ToString());

        form.Should().BeNull();
    }

    [Fact]
    public async Task Form_NoEncoderManageRight_ReturnsNothing()
    {
        (await EditPage(Mock.Of<IEncoderProfileForms>()).Form(Bravo.ToString())).Should().BeNull();
    }

    private static Mock<IHardwareBenchmark> Benchmark()
    {
        Mock<IHardwareBenchmark> benchmark = new();
        benchmark
            .Setup(b => b.GetCachedIndex())
            .Returns(
                new SpeedIndex(
                    new()
                    {
                        [new(VideoCodecType.H264, "x264", 1280, null)] = new(40, 1.5, Made),
                        [new(VideoCodecType.H265, "nvenc", 1920, "gpu0")] = new(90.5, 3.5, Made),
                    }
                )
            );
        benchmark.Setup(b => b.IsRunning).Returns(true);
        benchmark.Setup(b => b.NeedsRecalibration()).Returns(false);
        benchmark
            .Setup(b => b.CurrentProgress)
            .Returns(new BenchmarkProgress(42.5, 3, 9, "h264_nvenc 1920x1080", Made));
        return benchmark;
    }

    [Fact]
    public async Task Measurements_EncoderManageRight_ListsTheCachedSpeedsFastestFirst()
    {
        NMDataTable? table = await HardwarePage(Benchmark(), MediaPermissionKeys.EncoderManage)
            .Measurements(null);

        DashboardPages
            .Ids(table)
            .Should()
            .Equal("speed_H265_nvenc_1920_gpu0", "speed_H264_x264_1280_");
        DashboardSlotReads
            .ById(table, "fps")
            .Should()
            .Equal(
                new Dictionary<string, string>
                {
                    ["speed_H265_nvenc_1920_gpu0"] = "90.5",
                    ["speed_H264_x264_1280_"] = "40",
                }
            );
        DashboardSlotReads
            .ById(table, "speed")
            .Should()
            .Equal(
                new Dictionary<string, string>
                {
                    ["speed_H265_nvenc_1920_gpu0"] = "3.5",
                    ["speed_H264_x264_1280_"] = "1.5",
                }
            );
    }

    [Fact]
    public async Task Measurements_BenchmarkRunning_SummarisesTheProgress()
    {
        NMDataTable? table = await HardwarePage(Benchmark(), MediaPermissionKeys.EncoderManage)
            .Measurements(null);

        table!
            .Summary!.ToDictionary(entry => entry.Key, entry => $"{entry.Label}|{entry.Value}")
            .Should()
            .Equal(
                new Dictionary<string, string>
                {
                    ["is_running"] = $"{HardwarePageController.RunningLabel}|true",
                    ["needs_recalibration"] = $"{HardwarePageController.RecalibrationLabel}|false",
                    ["percent_complete"] = $"{HardwarePageController.ProgressLabel}|42",
                    ["stage"] = $"{HardwarePageController.StageLabel}|h264_nvenc 1920x1080",
                }
            );
    }

    [Fact]
    public async Task Measurements_NoEncoderManageRight_ReturnsNothing()
    {
        (await HardwarePage(Benchmark()).Measurements(null)).Should().BeNull();
    }
}
