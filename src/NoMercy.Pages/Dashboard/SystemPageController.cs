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

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NoMercy.Authorization;
using NoMercy.Database.Models.Users;
using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Forms;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Pages.Media.Activity;
using NoMercy.Problems;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard;

/// <summary>
/// The system of this server: what it is, what it uses, what it would interrupt, the hardware benchmark and the activity.
/// Its server tasks are the jobs page (pages/dashboard/jobs). Resources have no event, so they load again with the page.
/// </summary>
[Authorize(Policy = MediaPermissionKeys.ServerStatus)]
[Tags("Dashboard System")]
[Page("pages/dashboard/system", Title = "nav.system")]
public class SystemPageController(IServerStatus status, ActivityFeedReader feed) : StatusPage
{
    public const string RunBenchmarkId = "run-benchmark";

    private static readonly TableSort ByCodec = new() { Key = "codec", Descending = false };

    private static readonly IReadOnlyList<Column<BenchmarkFact>> BenchmarkColumns =
    [
        new("codec", "common.codec", ColumnKind.Text, row => row.Codec),
        new("encoder", "common.encoder", ColumnKind.Text, row => row.Encoder),
        new("width", "common.width", ColumnKind.Number, row => Raw.Number(row.Width)),
        new("device", "dashboard.system_info.device", ColumnKind.Text, row =>
            row.Device ?? string.Empty
        ),
        new("fps", "dashboard.jobs.fps", ColumnKind.Number, row => Raw.Number(row.Fps)),
        new("speed", "dashboard.system_info.speed_multiplier", ColumnKind.Number, row =>
            Raw.Number(row.SpeedMultiplier)
        ),
        new("measured_at", "common.measured", ColumnKind.Time, row => Raw.Time(row.MeasuredAt)),
    ];

    private static readonly IReadOnlyList<Column<DiskFact>> DiskColumns =
    [
        new("name", "dashboard.system_info.disk", ColumnKind.Text, row => row.Name),
        new("total", "dashboard.system_info.total", ColumnKind.Number, row =>
            Raw.Number(row.Total)
        ),
        new("available", "common.available", ColumnKind.Number, row => Raw.Number(row.Available)),
    ];

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public Task<NMDataTable?> Info() =>
        FactsOfInfo(MediaPermissionKeys.ServerInfo, ColumnKind.Text, TextRows);

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public Task<NMDataTable?> Started() =>
        FactsOfInfo(MediaPermissionKeys.ServerInfo, ColumnKind.Time, facts =>
            [new("started_at", "dashboard.jobs.started", Raw.Time(facts.StartedAt))]
        );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn<BenchmarkFacts>]
    [UpdateOn(When.PageLoad)]
    public Task<NMDataTable?> Flags() =>
        FactsOfInfo(MediaPermissionKeys.ServerStatus, ColumnKind.State, FlagRows);

    private async Task<NMDataTable?> FactsOfInfo(
        string right,
        string kind,
        Func<ServerFacts, IEnumerable<StatusRow>> rows
    )
    {
        if (!ClientInfo.Account.Can(right))
            return null;

        ServerFacts facts = await status.Info(Aborted);
        return Facts(right, kind, () => rows(facts));
    }

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public NMDataTable? Resources() =>
        Facts(MediaPermissionKeys.ServerStatus, ColumnKind.Number, () =>
            ResourceRows(status.Resources())
        );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public Task<NMDataTable?> Disks([FromBody] TableSort? sort) =>
        TableOf(
            MediaPermissionKeys.ServerStatus,
            () => Task.FromResult<IEnumerable<DiskFact>>(status.Resources().Disks),
            DiskColumns,
            row => row.Name,
            sort,
            new() { Key = "name", Descending = false }
        );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public NMDataTable? Workload() =>
        Facts(MediaPermissionKeys.ServerWorkload, ColumnKind.Number, () =>
        {
            WorkloadFacts load = status.Workload();
            return
            [
                new(
                    "active_streams",
                    "dashboard.system_info.active_streams",
                    Raw.Number(load.ActiveStreams)
                ),
                new(
                    "active_encodes",
                    "dashboard.system_info.active_encodes",
                    Raw.Number(load.ActiveEncodes)
                ),
            ];
        });

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<BenchmarkFacts>]
    public Task<NMDataTable?> Benchmark([FromBody] TableSort? sort) =>
        TableOf(
            MediaPermissionKeys.EncoderManage,
            () => Task.FromResult<IEnumerable<BenchmarkFact>>(status.Benchmark().Measurements),
            BenchmarkColumns,
            row => $"{row.Codec}|{row.Encoder}|{row.Width}|{row.Device}",
            sort,
            ByCodec
        );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public NMButton? BenchmarkRun() =>
        Button(
            MediaPermissionKeys.EncoderAdmin,
            "dashboard.hardware.run_benchmark",
            UiActions.Request<SystemPageController>(RunBenchmarkId, nameof(RunBenchmark))
        );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<ActivityLog>]
    public Task<IEnumerable<NMActivityItem>> Activity() => RecentActivity(feed);

    [HttpPost("benchmark/run")]
    public async Task<WriteAnswer> RunBenchmark()
    {
        if (!ClientInfo.Account.Can(MediaPermissionKeys.EncoderAdmin))
            throw new ServerError(ProblemCatalogue.Auth.Forbidden, "Not allowed to do this");

        WriteResult<int> result = await status.RunBenchmark(Aborted);
        result.OrThrow();
        return await Tell(Change.Of<BenchmarkFacts>(), "dashboard.hardware.benchmark_started");
    }

    private static IEnumerable<StatusRow> TextRows(ServerFacts facts) =>
        [
            new("server", "common.server", facts.Name),
            new("cpu", "dashboard.system_info.processor", string.Join(", ", facts.Cpu)),
            new("gpu", "dashboard.system_info.graphics", string.Join(", ", facts.Gpu)),
            new("os", "nav.system", facts.Os),
            new("arch", "common.architecture", facts.Arch),
            new("version", "common.version", facts.Version ?? string.Empty),
        ];

    private IEnumerable<StatusRow> FlagRows(ServerFacts facts)
    {
        BenchmarkFacts benchmark = status.Benchmark();

        return
        [
            new(
                "setup_complete",
                "dashboard.system_info.setup_complete",
                Raw.Flag(facts.SetupComplete)
            ),
            new(
                "benchmark_running",
                "dashboard.hardware.benchmark_running",
                Raw.Flag(benchmark.IsRunning)
            ),
            new(
                "needs_recalibration",
                "dashboard.system_info.benchmark_out_of_date",
                Raw.Flag(benchmark.NeedsRecalibration)
            ),
        ];
    }

    private static IEnumerable<StatusRow> ResourceRows(ResourceFacts read) =>
        [
            new("cpu", "dashboard.system_info.processor_use", Raw.Number(read.CpuTotal)),
            new("memory_use", "dashboard.system_info.memory_in_use", Raw.Number(read.MemoryUse)),
            new(
                "memory_available",
                "dashboard.system_info.memory_available",
                Raw.Number(read.MemoryAvailable)
            ),
            new("memory_total", "dashboard.system_info.memory_total", Raw.Number(read.MemoryTotal)),
            .. read.Gpus.SelectMany(GpuRows),
        ];

    private static StatusRow GpuRow(GpuFact gpu, string part, Text label, double use) =>
        new($"gpu_{part}:{gpu.Name}", label, Raw.Number(use), Device: gpu.Name);

    private static IEnumerable<StatusRow> GpuRows(GpuFact gpu) =>
        [
            GpuRow(gpu, "core", "dashboard.system_info.gpu_core", gpu.Core),
            GpuRow(gpu, "memory", "dashboard.system_info.gpu_memory", gpu.Memory),
            GpuRow(gpu, "encode", "dashboard.system_info.gpu_encode", gpu.Encode),
            GpuRow(gpu, "decode", "dashboard.system_info.gpu_decode", gpu.Decode),
            GpuRow(gpu, "power", "dashboard.system_info.gpu_power", gpu.Power),
        ];
}
