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
using NoMercy.Encoder.Hardware;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Encoding;

/// <summary>One measured encoder speed: what ran, on which device, and how fast.</summary>
public sealed record HardwareRow(SpeedKey Key, SpeedMeasurement Speed);

/// <summary>The hardware benchmark beside GET /dashboard/hardware/benchmark. Running it needs the encoder admin right.</summary>
[Authorize(Policy = MediaPermissionKeys.EncoderManage)]
[Tags("Dashboard Hardware")]
[Page("pages/dashboard/hardware", Title = "nav.hardware")]
public class HardwarePageController(IHardwareBenchmark benchmark, DashboardTableSettings settings)
    : DashboardPage
{
    public const string RunningLabel = "dashboard.hardware.benchmark_running";
    public const string RecalibrationLabel = "dashboard.hardware.needs_recalibration";
    public const string ProgressLabel = "common.progress";
    public const string StageLabel = "dashboard.jobs.stage";
    public const string Finished = "dashboard.hardware.benchmark_complete";

    private static readonly TableSort Fastest = new() { Key = "speed", Descending = true };

    private static readonly IReadOnlyList<Column<HardwareRow>> Columns =
    [
        new("codec", "common.codec", ColumnKind.Text, row => row.Key.Codec.ToString()),
        new("encoder", "common.encoder", ColumnKind.Text, row => row.Key.Encoder),
        new("width", "common.width", ColumnKind.Number, row => Raw.Number(row.Key.Width)),
        new("device", "dashboard.system_info.device", ColumnKind.Text, row =>
            row.Key.DeviceName ?? string.Empty
        ),
        new("fps", "dashboard.jobs.fps", ColumnKind.Number, row => Raw.Number(row.Speed.Fps)),
        new("speed", "dashboard.jobs.speed", ColumnKind.Number, row =>
            Raw.Number(row.Speed.SpeedMultiplier)
        ),
        new("measured_at", "common.measured", ColumnKind.Time, row =>
            Raw.Time(row.Speed.MeasuredAt)
        ),
    ];

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<SpeedIndex>]
    [Words(RunningLabel, RecalibrationLabel, ProgressLabel, StageLabel)]
    public Task<NMDataTable?> Measurements([FromBody] TableSort? sort) =>
        TableOf(
            MediaPermissionKeys.EncoderManage,
            () => Task.FromResult(Rows()),
            Columns,
            row => $"speed_{row.Key.Codec}_{row.Key.Encoder}_{row.Key.Width}_{row.Key.DeviceName}",
            sort,
            Fastest,
            summary: () => Task.FromResult(Summary())
        );

    [Authorize(Policy = MediaPermissionKeys.EncoderAdmin)]
    [HttpPost("run")]
    public async Task<WriteAnswer> Run()
    {
        await benchmark.CalibrateAsync(Aborted);
        return await Tell(Change.Of<SpeedIndex>(), Finished);
    }

    private IEnumerable<HardwareRow> Rows() =>
        benchmark
            .GetCachedIndex()
            .Measurements.Select(pair => new HardwareRow(pair.Key, pair.Value))
            .Take(settings.RowLimit);

    private IReadOnlyList<DataTableSummary> Summary()
    {
        BenchmarkProgress? progress = benchmark.CurrentProgress;
        return TableSummary.From(
            TableSummary.Text("is_running", RunningLabel, Raw.Flag(benchmark.IsRunning)),
            TableSummary.Text(
                "needs_recalibration",
                RecalibrationLabel,
                Raw.Flag(benchmark.NeedsRecalibration())
            ),
            TableSummary.Count(
                "percent_complete",
                ProgressLabel,
                (long)(progress?.PercentComplete ?? 0)
            ),
            TableSummary.Text("stage", StageLabel, progress?.Stage ?? string.Empty)
        );
    }
}
