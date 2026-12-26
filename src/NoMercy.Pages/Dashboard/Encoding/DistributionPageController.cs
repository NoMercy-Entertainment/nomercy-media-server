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
using Newtonsoft.Json;
using NoMercy.Authorization;
using NoMercy.Encoder.Distribution;
using NoMercy.Encoder.Hardware;
using NoMercy.Encoder.Jobs;
using NoMercy.Events.Encoding;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Forms;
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

/// <summary>What the dispatch form sends: the task lines.</summary>
public sealed record DispatchForm
{
    [JsonProperty("tasks")]
    public string? Tasks { get; init; }
}

/// <summary>Remote encoding workers and the tasks they run, beside GET distribution/workers. Only an encoder admin sees them.</summary>
[Authorize(Policy = MediaPermissionKeys.EncoderAdmin)]
[Tags("Dashboard Distribution")]
[Page("pages/dashboard/distribution", Title = "dashboard.distribution.distribution")]
public class DistributionPageController(
    InMemoryRemoteWorkerRegistry registry,
    ITaskProgressStore progress,
    IDistributionWrites writes,
    DashboardTableSettings settings
) : ActionTablePage<WorkerRow, DistributionPageController>
{
    public const string Unregister = "unregister";
    public const string DispatchId = "distribution-dispatch";

    protected override string RowPrefix => "worker_";

    protected override Change ActionChange => Change.Of<WorkerRow>();

    protected override IReadOnlyList<RowAction<WorkerRow>> Actions =>
        [
            new(
                Unregister,
                "dashboard.distribution.unregister",
                MediaPermissionKeys.EncoderAdmin,
                (key, _) =>
                {
                    writes.Unregister(key).OrThrow();
                    return Task.CompletedTask;
                }
            ),
        ];

    private static readonly TableView<WorkerRow> Workers = new(
        MediaPermissionKeys.EncoderAdmin,
        [
            new("worker_id", "dashboard.distribution.worker", ColumnKind.Text, row => row.WorkerId),
            new("status", "common.status", ColumnKind.Text, row => row.Status),
            new("gpu_slots", "dashboard.distribution.free_gpu_slots", ColumnKind.Number, row =>
                Raw.Number(row.GpuSlots)
            ),
            new("cpu_threads", "dashboard.distribution.free_cpu_threads", ColumnKind.Number, row =>
                Raw.Number(row.CpuThreads)
            ),
            new("cpu_cores", "dashboard.distribution.cpu_cores", ColumnKind.Number, row =>
                Raw.Number(row.CpuCores)
            ),
            new("gpu_count", "dashboard.distribution.gpus", ColumnKind.Number, row =>
                Raw.Number(row.GpuCount)
            ),
            new("failures", "dashboard.distribution.failures_in_a_row", ColumnKind.Number, row =>
                Raw.Number(row.Failures)
            ),
            new("last_seen", "common.last_seen", ColumnKind.Time, row => Raw.Time(row.LastSeenUtc)),
        ],
        row => row.WorkerId,
        new() { Key = "worker_id" },
        Unregister
    );

    private static readonly TableView<TaskProgressSnapshot> Tasks = new(
        MediaPermissionKeys.EncoderAdmin,
        [
            new("task_id", "dashboard.distribution.task", ColumnKind.Text, row => row.TaskId),
            new("worker_id", "dashboard.distribution.worker", ColumnKind.Text, row => row.WorkerId),
            new("stage", "dashboard.jobs.stage", ColumnKind.Text, row => row.CurrentStage),
            new("percent", "dashboard.distribution.percent", ColumnKind.Number, row =>
                Raw.Number(row.PercentComplete)
            ),
            new("fps", "dashboard.jobs.fps", ColumnKind.Number, row => Optional(row.CurrentFps)),
            new("speed", "dashboard.jobs.speed", ColumnKind.Number, row =>
                Optional(row.CurrentSpeed)
            ),
            new("received_at", "common.updated", ColumnKind.Time, row =>
                Raw.Time(row.ReceivedAtUtc)
            ),
        ],
        row => row.TaskId,
        new() { Key = "percent", Descending = true }
    );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public Task<NMDataTable?> WorkerList([FromBody] TableSort? sort) =>
        ActionTableOf(Workers, () => Task.FromResult(WorkerRows()), sort);

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public NMContainer? Dispatch() =>
        ClientInfo.Account.Can(MediaPermissionKeys.EncoderAdmin) switch
        {
            true => FormFields.Group(
                FormFields.Form(
                    "dashboard.distribution.dispatch_tasks",
                    UiActions.Request<DistributionPageController>(
                        DispatchId,
                        nameof(DispatchTasks)
                    ),
                    FormFields.Text("tasks", "dashboard.distribution.tasks_format")
                )
            ),
            false => null,
        };

    [HttpPost("dispatch")]
    public async Task<WriteAnswer> DispatchTasks([FromBody] DispatchForm form)
    {
        string lines = FormFields.Required(form.Tasks, "tasks");
        WriteResult<DispatchSummary> result = await writes.Dispatch([.. ChoicesOf(lines)], Aborted);
        DispatchSummary summary = result.OrThrow();
        return await Changed(
            new Text(
                "dashboard.distribution.dispatched",
                new { tasks = summary.Tasks.Count, workers = summary.AvailableWorkers }
            )
        );
    }

    private static IEnumerable<DispatchChoice> ChoicesOf(string lines) =>
        lines
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(line => line.Split('|', 2, StringSplitOptions.TrimEntries))
            .Select(parts =>
                parts.Length switch
                {
                    2 => new DispatchChoice(parts[1], parts[0]),
                    _ => new DispatchChoice(parts[0]),
                }
            );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<EncodingProgressUpdatedEvent>]
    public Task<NMDataTable?> TaskProgress([FromBody] TableSort? sort) =>
        TableOf(
            Tasks.Right,
            () =>
                Task.FromResult<IEnumerable<TaskProgressSnapshot>>([
                    .. progress.GetAll().Take(settings.RowLimit),
                ]),
            Tasks.Columns,
            row => (string)Tasks.Key(row),
            sort,
            Tasks.Fallback
        );

    private static string? Optional(double? value) =>
        value switch
        {
            { } number => Raw.Number(number),
            _ => null,
        };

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
                    snapshot.CooldownUntilUtc switch
                    {
                        null => "active",
                        _ => "cooldown",
                    },
                    budget.AvailableGpuSlots,
                    budget.AvailableCpuThreads,
                    capabilities.CpuCores,
                    capabilities.Gpus.Count,
                    snapshot.ConsecutiveFailures,
                    snapshot.LastSeenUtc
                );
            });
}
