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
[Page("pages/dashboard/system", Title = "System")]
public class SystemPageController(IServerStatus status, ActivityFeedReader feed) : StatusPage
{
    public const string RunBenchmarkId = "run-benchmark";

    private static readonly TableSort ByCodec = new() { Key = "codec", Descending = false };

    private static readonly IReadOnlyList<Column<BenchmarkFact>> BenchmarkColumns =
    [
        new("codec", "Codec", ColumnKind.Text, row => row.Codec),
        new("encoder", "Encoder", ColumnKind.Text, row => row.Encoder),
        new("width", "Width", ColumnKind.Number, row => Raw.Number(row.Width)),
        new("device", "Device", ColumnKind.Text, row => row.Device ?? string.Empty),
        new("fps", "Frames per second", ColumnKind.Number, row => Raw.Number(row.Fps)),
        new("speed", "Speed multiplier", ColumnKind.Number, row => Raw.Number(row.SpeedMultiplier)),
        new("measured_at", "Measured", ColumnKind.Time, row => Raw.Time(row.MeasuredAt)),
    ];

    private static readonly IReadOnlyList<Column<DiskFact>> DiskColumns =
    [
        new("name", "Disk", ColumnKind.Text, row => row.Name),
        new("total", "Total", ColumnKind.Number, row => Raw.Number(row.Total)),
        new("available", "Available", ColumnKind.Number, row => Raw.Number(row.Available)),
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
            [new("started_at", "Started", Raw.Time(facts.StartedAt))]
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
                new("active_streams", "Active streams", Raw.Number(load.ActiveStreams)),
                new("active_encodes", "Active encodes", Raw.Number(load.ActiveEncodes)),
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
            "Run the hardware benchmark",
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
        return await Tell(Change.Of<BenchmarkFacts>(), "Benchmark started");
    }

    private static IEnumerable<StatusRow> TextRows(ServerFacts facts) =>
        [
            new("server", "Server", facts.Name),
            new("cpu", "Processor", string.Join(", ", facts.Cpu)),
            new("gpu", "Graphics", string.Join(", ", facts.Gpu)),
            new("os", "System", facts.Os),
            new("arch", "Architecture", facts.Arch),
            new("version", "Version", facts.Version ?? string.Empty),
        ];

    private IEnumerable<StatusRow> FlagRows(ServerFacts facts)
    {
        BenchmarkFacts benchmark = status.Benchmark();

        return
        [
            new("setup_complete", "Setup complete", Raw.Flag(facts.SetupComplete)),
            new("benchmark_running", "Benchmark running", Raw.Flag(benchmark.IsRunning)),
            new(
                "needs_recalibration",
                "Benchmark out of date",
                Raw.Flag(benchmark.NeedsRecalibration)
            ),
        ];
    }

    private static IEnumerable<StatusRow> ResourceRows(ResourceFacts read) =>
        [
            new("cpu", "Processor use", Raw.Number(read.CpuTotal)),
            new("memory_use", "Memory in use", Raw.Number(read.MemoryUse)),
            new("memory_available", "Memory available", Raw.Number(read.MemoryAvailable)),
            new("memory_total", "Memory total", Raw.Number(read.MemoryTotal)),
            .. read.Gpus.SelectMany(GpuRows),
        ];

    private static IEnumerable<StatusRow> GpuRows(GpuFact gpu) =>
        [
            new($"gpu_core:{gpu.Name}", $"{gpu.Name} core", Raw.Number(gpu.Core)),
            new($"gpu_memory:{gpu.Name}", $"{gpu.Name} memory", Raw.Number(gpu.Memory)),
            new($"gpu_encode:{gpu.Name}", $"{gpu.Name} encode", Raw.Number(gpu.Encode)),
            new($"gpu_decode:{gpu.Name}", $"{gpu.Name} decode", Raw.Number(gpu.Decode)),
            new($"gpu_power:{gpu.Name}", $"{gpu.Name} power", Raw.Number(gpu.Power)),
        ];
}
