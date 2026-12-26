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
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Rune;
using NoMercy.Tests.Database.Queries.Budget;
using Xunit;

namespace NoMercy.Tests.Pages.Dashboard;

[Trait("Category", "Unit")]
public sealed class DashboardSystemDataTests
{
    private static readonly DateTime Started = new(2026, 12, 10, 8, 30, 0, DateTimeKind.Utc);
    private static readonly BudgetDatabase Database = new(movies: 0, shows: 0, extra: context =>
        context.ActivityLogs.AddRange(
            DashboardSlotReads.Logged("system-old", BudgetDatabase.Caller, 2),
            DashboardSlotReads.Logged("system-new", BudgetDatabase.Caller, 9)
        )
    );

    private static Mock<IServerStatus> Status()
    {
        Mock<IServerStatus> status = new();
        status
            .Setup(s => s.Info(It.IsAny<CancellationToken>()))
            .ReturnsAsync(
                new ServerFacts(
                    "Den",
                    ["Ryzen 7", "Core i5"],
                    ["RTX 4070"],
                    "Debian",
                    "arm64",
                    "9.8.7",
                    Started,
                    false
                )
            );
        status
            .Setup(s => s.Resources())
            .Returns(
                new ResourceFacts(
                    12.5,
                    4096,
                    2048,
                    6144,
                    [new GpuFact("RTX", 1.5, 2.5, 3.5, 4.5, 5.5)],
                    [
                        new DiskFact("sda", 1000, 400),
                        new DiskFact("nvme0", 500, 100),
                    ]
                )
            );
        status.Setup(s => s.Workload()).Returns(new WorkloadFacts(3, 2, false));
        status
            .Setup(s => s.Benchmark())
            .Returns(
                new BenchmarkFacts(
                    [
                        new BenchmarkFact("hevc", "nvenc", 1920, "gpu0", 90.5, 3.5, Started),
                        new BenchmarkFact("h264", "x264", 1280, null, 40, 1.5, Started),
                    ],
                    true,
                    false,
                    null,
                    null
                )
            );
        return status;
    }

    private static SystemPageController Page(params string[] rights) =>
        new(Status().Object, DashboardSlotReads.FeedOf(Database))
        {
            ControllerContext = DashboardPages.As(BudgetDatabase.Caller, rights),
        };

    [Fact]
    public async Task Info_ServerInfoRight_ReturnsEverySeededFact()
    {
        SystemPageController page = Page(MediaPermissionKeys.ServerInfo);

        NMDataTable? table = await page.Info();

        DashboardSlotReads
            .ById(table, "value")
            .Should()
            .Equal(
                new Dictionary<string, string>
                {
                    ["arch"] = "arm64",
                    ["gpu"] = "RTX 4070",
                    ["cpu"] = "Ryzen 7, Core i5",
                    ["server"] = "Den",
                    ["os"] = "Debian",
                    ["version"] = "9.8.7",
                }
            );
    }

    [Fact]
    public async Task Info_NoRight_ReturnsNothing()
    {
        SystemPageController page = Page();

        (await page.Info()).Should().BeNull();
    }

    [Fact]
    public async Task Started_ServerInfoRight_ReturnsTheStartTimeAsIso()
    {
        SystemPageController page = Page(MediaPermissionKeys.ServerInfo);

        NMDataTable? table = await page.Started();

        DashboardSlotReads
            .ById(table, "value")
            .Should()
            .Equal(new Dictionary<string, string> { ["started_at"] = Raw.Time(Started) });
    }

    [Fact]
    public async Task Flags_ServerStatusRight_ReturnsSetupAndBenchmarkFlags()
    {
        SystemPageController page = Page(MediaPermissionKeys.ServerStatus);

        NMDataTable? table = await page.Flags();

        DashboardSlotReads
            .ById(table, "value")
            .Should()
            .Equal(
                new Dictionary<string, string>
                {
                    ["setup_complete"] = "false",
                    ["benchmark_running"] = "false",
                    ["needs_recalibration"] = "true",
                }
            );
    }

    [Fact]
    public void Resources_ServerStatusRight_ReturnsMachineAndGpuReadings()
    {
        SystemPageController page = Page(MediaPermissionKeys.ServerStatus);

        NMDataTable? table = page.Resources();

        DashboardSlotReads
            .ById(table, "value")
            .Should()
            .Equal(
                new Dictionary<string, string>
                {
                    ["cpu"] = "12.5",
                    ["memory_use"] = "4096",
                    ["memory_available"] = "2048",
                    ["memory_total"] = "6144",
                    ["gpu_core:RTX"] = "1.5",
                    ["gpu_memory:RTX"] = "2.5",
                    ["gpu_encode:RTX"] = "3.5",
                    ["gpu_decode:RTX"] = "4.5",
                    ["gpu_power:RTX"] = "5.5",
                }
            );
    }

    [Fact]
    public async Task Disks_ServerStatusRight_ReturnsEachDiskSortedByName()
    {
        SystemPageController page = Page(MediaPermissionKeys.ServerStatus);

        NMDataTable? table = await page.Disks(null);

        DashboardPages.Ids(table).Should().Equal("nvme0", "sda");
        DashboardSlotReads
            .ById(table, "available")
            .Should()
            .Equal(new Dictionary<string, string> { ["nvme0"] = "100", ["sda"] = "400" });
        DashboardSlotReads
            .ById(table, "total")
            .Should()
            .Equal(new Dictionary<string, string> { ["nvme0"] = "500", ["sda"] = "1000" });
    }

    [Fact]
    public void Workload_ServerWorkloadRight_CountsStreamsAndEncodes()
    {
        SystemPageController page = Page(MediaPermissionKeys.ServerWorkload);

        NMDataTable? table = page.Workload();

        DashboardSlotReads
            .ById(table, "value")
            .Should()
            .Equal(
                new Dictionary<string, string>
                {
                    ["active_streams"] = "3",
                    ["active_encodes"] = "2",
                }
            );
    }

    [Fact]
    public async Task Benchmark_EncoderManageRight_ReturnsMeasurementsSortedByCodec()
    {
        SystemPageController page = Page(MediaPermissionKeys.EncoderManage);

        NMDataTable? table = await page.Benchmark(null);

        DashboardPages.Ids(table).Should().Equal("h264|x264|1280|", "hevc|nvenc|1920|gpu0");
        DashboardSlotReads
            .ById(table, "fps")
            .Should()
            .Equal(
                new Dictionary<string, string>
                {
                    ["h264|x264|1280|"] = "40",
                    ["hevc|nvenc|1920|gpu0"] = "90.5",
                }
            );
    }

    [Fact]
    public void BenchmarkRun_EncoderAdminRight_OffersTheRunRequest()
    {
        SystemPageController page = Page(MediaPermissionKeys.EncoderAdmin);

        DashboardSlotReads
            .Strings(page.BenchmarkRun())
            .Should()
            .Contain("dashboard.hardware.run_benchmark")
            .And.Contain("/pages/dashboard/system/benchmark/run");
    }

    [Fact]
    public void BenchmarkRun_WithoutEncoderAdminRight_OffersNoButton()
    {
        SystemPageController page = Page(MediaPermissionKeys.EncoderManage);

        page.BenchmarkRun().Should().BeNull();
    }

    [Fact]
    public async Task Activity_ActivityReadRight_ListsTheCallersRowsNewestFirst()
    {
        SystemPageController page = Page(MediaPermissionKeys.ActivityRead);

        List<NMActivityItem> items = [.. await page.Activity()];

        items.Select(item => item.Kind).Should().Equal("system-new", "system-old");
    }
}
