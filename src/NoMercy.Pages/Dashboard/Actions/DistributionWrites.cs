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

using NoMercy.Encoder.Composition;
using NoMercy.Encoder.Distribution;

namespace NoMercy.Pages.Dashboard.Actions;

/// <summary>The distribution writes the old worker and dispatch routes share with the page.</summary>
public sealed class DistributionWrites(
    InMemoryRemoteWorkerRegistry registry,
    IWorkerDispatcher dispatcher,
    EncoderOptions encoderOptions
) : IDistributionWrites
{
    public const string NoTasks = "tasks must be a non-empty array";

    public WriteResult<string> Unregister(string workerId) =>
        registry.Unregister(workerId) switch
        {
            true => WriteResult<string>.Done(workerId, "Worker unregistered"),
            false => WriteResult<string>.Refused(
                WriteStatus.NotFound,
                $"Worker '{workerId}' is not registered"
            ),
        };

    public async Task<WriteResult<DispatchSummary>> Dispatch(
        IReadOnlyList<DispatchChoice> tasks,
        CancellationToken ct
    )
    {
        if (tasks.Count == 0)
            return WriteResult<DispatchSummary>.Refused(WriteStatus.BadRequest, NoTasks);

        DispatchResult[] results = await dispatcher
            .DispatchAsync([.. tasks.Select(TaskOf)], ct)
            .ConfigureAwait(false);

        return WriteResult<DispatchSummary>.Done(
            new(dispatcher.AvailableWorkerCount, encoderOptions.IsDistributedEncodingEnabled, results),
            "Tasks dispatched"
        );
    }

    private static EncodeTask TaskOf(DispatchChoice task) =>
        new(
            TaskId: task.TaskId ?? Guid.NewGuid().ToString("N"),
            Command: new(
                Executable: "ffmpeg",
                Arguments: task.Arguments?.ToArray() ?? [],
                WorkingDirectory: null
            ),
            OutputPath: task.OutputPath,
            Type: task.TaskType,
            TimeRangeStart: Seconds(task.TimeRangeStartSeconds),
            TimeRangeDuration: Seconds(task.TimeRangeDurationSeconds),
            InputPath: task.InputPath,
            SourceDuration: Seconds(task.SourceDurationSeconds)
        );

    private static TimeSpan? Seconds(double? seconds) =>
        seconds switch
        {
            > 0 => TimeSpan.FromSeconds(seconds.Value),
            _ => null,
        };
}
