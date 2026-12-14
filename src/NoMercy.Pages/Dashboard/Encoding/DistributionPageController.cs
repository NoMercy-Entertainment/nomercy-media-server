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
using Microsoft.AspNetCore.Mvc;
using NoMercy.Authorization;
using NoMercy.Encoder.Distribution;
using NoMercy.Encoder.Hardware;
using NoMercy.Encoder.Jobs;
using NoMercy.Events.Encoding;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Encoding;

/// <summary>One remote encoding worker and how healthy it is.</summary>
public sealed record WorkerRow(
    string WorkerId,
    string Status,
    int GpuSlots,
    int CpuThreads,
    int CpuCores,
    int GpuCount,
    int Failures,
    DateTime LastSeenUtc
);

/// <summary>Remote encoding workers and the tasks they run, beside GET distribution/workers. Only an encoder admin sees them.</summary>
[Authorize(Policy = MediaPermissionKeys.EncoderAdmin)]
[Tags("Dashboard Distribution")]
[Page("pages/dashboard/distribution", Title = "Distribution")]
public class DistributionPageController(
    InMemoryRemoteWorkerRegistry registry,
    ITaskProgressStore progress,
    DashboardTableSettings settings
) : DashboardPage
{
    private static readonly TableView<WorkerRow> Workers = new(
        MediaPermissionKeys.EncoderAdmin,
        [
            new("worker_id", "Worker", ColumnKind.Text, row => row.WorkerId),
            new("status", "Status", ColumnKind.Text, row => row.Status),
            new("gpu_slots", "Free GPU slots", ColumnKind.Number, row => Raw.Number(row.GpuSlots)),
            new("cpu_threads", "Free CPU threads", ColumnKind.Number, row => Raw.Number(row.CpuThreads)),
            new("cpu_cores", "CPU cores", ColumnKind.Number, row => Raw.Number(row.CpuCores)),
            new("gpu_count", "GPUs", ColumnKind.Number, row => Raw.Number(row.GpuCount)),
            new("failures", "Failures in a row", ColumnKind.Number, row => Raw.Number(row.Failures)),
            new("last_seen", "Last seen", ColumnKind.Time, row => Raw.Time(row.LastSeenUtc)),
        ],
        row => row.WorkerId,
        new() { Key = "worker_id" }
    );

    private static readonly TableView<TaskProgressSnapshot> Tasks = new(
        MediaPermissionKeys.EncoderAdmin,
        [
            new("task_id", "Task", ColumnKind.Text, row => row.TaskId),
            new("worker_id", "Worker", ColumnKind.Text, row => row.WorkerId),
            new("stage", "Stage", ColumnKind.Text, row => row.CurrentStage),
            new("percent", "Percent", ColumnKind.Number, row => Raw.Number(row.PercentComplete)),
            new("fps", "Frames per second", ColumnKind.Number, row => Optional(row.CurrentFps)),
            new("speed", "Speed", ColumnKind.Number, row => Optional(row.CurrentSpeed)),
            new("received_at", "Updated", ColumnKind.Time, row => Raw.Time(row.ReceivedAtUtc)),
        ],
        row => row.TaskId,
        new() { Key = "percent", Descending = true }
    );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public Task<NMDataTable?> WorkerList([FromBody] TableSort? sort) =>
        TableOf(
            Workers.Right,
            () => Task.FromResult(WorkerRows()),
            Workers.Columns,
            row => (string)Workers.Key(row),
            sort,
            Workers.Fallback
        );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<EncodingProgressUpdatedEvent>]
    public Task<NMDataTable?> TaskProgress([FromBody] TableSort? sort) =>
        TableOf(
            Tasks.Right,
            () => Task.FromResult<IEnumerable<TaskProgressSnapshot>>(
                [.. progress.GetAll().Take(settings.RowLimit)]
            ),
            Tasks.Columns,
            row => (string)Tasks.Key(row),
            sort,
            Tasks.Fallback
        );

    private static string? Optional(double? value) => value is { } number ? Raw.Number(number) : null;

    private IEnumerable<WorkerRow> WorkerRows() =>
        registry
            .GetAllWorkersWithHealth()
            .Take(settings.RowLimit)
            .Select(snapshot =>
            {
                ResourceBudgetSnapshot budget = snapshot.Worker.GetAvailableBudget();
                IHardwareCapabilities capabilities = snapshot.Worker.GetCapabilities();

                return new WorkerRow(
                    snapshot.Worker.WorkerId,
                    snapshot.CooldownUntilUtc is null ? "active" : "cooldown",
                    budget.AvailableGpuSlots,
                    budget.AvailableCpuThreads,
                    capabilities.CpuCores,
                    capabilities.Gpus.Count,
                    snapshot.ConsecutiveFailures,
                    snapshot.LastSeenUtc
                );
            });
}
