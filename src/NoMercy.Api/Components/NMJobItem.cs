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

using NoMercy.Database.Queries.Jobs;
using NoMercy.Rune;

namespace NoMercy.Api.Components;

/// <summary>
/// One running job of the owner's jobs page. The client joins the job's room (job:{JobId}) and
/// fills the kind, percent and message from the JobProgress reports; the values here are raw.
/// </summary>
public sealed class NMJobItem : Component<NMJobItem>
{
    public override string Type => "NMJobItem";

    public int JobId { get; private set; }
    public string Queue { get; private set; } = string.Empty;
    public DateTime StartedAt { get; private set; }

    public static NMJobItem From(RunningJobRow row) =>
        new NMJobItem().WithId($"job_{row.Id}").Filled(row);

    private NMJobItem Filled(RunningJobRow row) =>
        With(() =>
        {
            JobId = row.Id;
            Queue = row.Queue;
            StartedAt = row.StartedAt;
        });
}
