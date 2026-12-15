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

using NoMercy.Encoder.Distribution;

namespace NoMercy.Pages.Dashboard.Actions;

/// <summary>One encode task a person asks the coordinator to hand to a worker.</summary>
public sealed record DispatchChoice(
    string OutputPath,
    string? TaskId = null,
    IReadOnlyList<string>? Arguments = null,
    EncodeTaskType TaskType = EncodeTaskType.QualityVariant,
    string? InputPath = null,
    double? SourceDurationSeconds = null,
    double? TimeRangeStartSeconds = null,
    double? TimeRangeDurationSeconds = null
);

/// <summary>Where the coordinator put each task.</summary>
public sealed record DispatchSummary(
    int AvailableWorkers,
    bool DistributionEnabled,
    IReadOnlyList<DispatchResult> Tasks
);

/// <summary>The write paths of the distribution page: drop a worker, hand out tasks.</summary>
public interface IDistributionWrites
{
    WriteResult<string> Unregister(string workerId);

    Task<WriteResult<DispatchSummary>> Dispatch(
        IReadOnlyList<DispatchChoice> tasks,
        CancellationToken ct
    );
}
