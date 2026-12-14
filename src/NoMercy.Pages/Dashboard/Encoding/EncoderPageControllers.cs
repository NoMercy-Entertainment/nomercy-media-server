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
using NoMercy.Database.Models.Media;
using NoMercy.Database.Models.Queue;
using NoMercy.Database.Queries.Dashboard;
using NoMercy.Database.Queries.Jobs;
using NoMercy.Events.Encoding;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Encoding;

/// <summary>The jobs of the encoder queues, running first. Only a caller who manages tasks reads them.</summary>
[Authorize(Policy = MediaPermissionKeys.TasksManage)]
[Tags("Dashboard Encoding")]
[Page("pages/dashboard/encoding", Title = "Encoding")]
public class EncodingPageController(
    JobQueries queries,
    DashboardTableSettings settings,
    IEncodingQueueWrites writes
) : ActionTablePage<EncoderJobRow, EncodingPageController>
{
    public const string Cancel = "cancel";
    public const string Priority = "priority";
    private const string Missing = "Job not found";

    private static readonly TableSort Running = new() { Key = "status", Descending = true };

    protected override string RowPrefix => "job_";

    protected override Change ActionChange => Change.Of<QueueJob>();

    protected override IReadOnlyList<RowAction<EncoderJobRow>> Actions =>
        [
            new(Cancel, "Cancel", MediaPermissionKeys.TasksManage, async (key, ct) =>
                RowKeys.Found(await writes.Cancel(RowKeys.IntOf(key), ct), Missing)
            ),
            RowAction<EncoderJobRow>.WithValue(Priority, "Set priority", MediaPermissionKeys.TasksManage, async (key, value, ct) =>
                RowKeys.Found(
                    await writes.SetPriority(RowKeys.IntOf(key), RowKeys.IntValueOf(value), ct),
                    Missing
                )
            ),
        ];

    private static readonly IReadOnlyList<Column<EncoderJobRow>> Columns =
    [
        new("queue", "Queue", ColumnKind.Text, row => row.Queue),
        new("status", "Status", ColumnKind.State, row => row.Running ? "running" : "pending"),
        new("priority", "Priority", ColumnKind.Number, row => Raw.Number(row.Priority)),
        new("attempts", "Attempts", ColumnKind.Number, row => Raw.Number(row.Attempts)),
        new("created_at", "Queued", ColumnKind.Time, row => Raw.Time(row.CreatedAt)),
    ];

    private static readonly TableView<EncoderJobRow> View =
        new(MediaPermissionKeys.TasksManage, Columns, row => row.Id, Running, Cancel, Priority);

    /// <summary>Progress events change the running rows, so the table loads again on each of them.</summary>
    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<QueueJob>, UpdateOn<EncodingProgressUpdatedEvent>]
    public Task<NMDataTable?> Queue([FromBody] TableSort? sort) =>
        ActionTableOf(View, async () => await queries.Encoder(settings.RowLimit, Aborted), sort);
}

/// <summary>What a client sends to the profiles slot: the sort and the tag to keep.</summary>
public sealed record EncoderProfilesRequest : TableSort
{
    public const string TagField = "tag";

    [JsonProperty(TagField)]
    public string? Tag { get; init; }
}

/// <summary>The encoding profiles, built-in first. Only a caller who manages the encoder reads them.</summary>
[Authorize(Policy = MediaPermissionKeys.EncoderManage)]
[Tags("Dashboard Encoder Profiles")]
[Page("pages/dashboard/encoderprofiles", Title = "Encoder profiles")]
public class EncoderProfilesPageController(
    EncoderQueries queries,
    DashboardTableSettings settings,
    IEncoderProfileWrites writes
) : ActionTablePage<EncoderProfileRow, EncoderProfilesPageController>
{
    public const string Delete = "delete";

    private static readonly TableSort ByName = new() { Key = "name", Descending = false };

    protected override string RowPrefix => "profile_";

    protected override Change ActionChange => Change.Of<EncodingPreset>();

    protected override IReadOnlyList<RowAction<EncoderProfileRow>> Actions =>
        [
            new(Delete, "Delete", MediaPermissionKeys.EncoderManage, async (key, ct) =>
                (await writes.Delete(RowKeys.UlidOf(key), ct)).OrThrow(),
                row => !row.IsBuiltIn
            ),
        ];

    private static readonly IReadOnlyList<Column<EncoderProfileRow>> Columns =
    [
        new("name", "Name", ColumnKind.Text, row => row.Name),
        new("built_in", "Built in", ColumnKind.State, row => Raw.Flag(row.IsBuiltIn)),
        new("updated_at", "Updated", ColumnKind.Time, row => Raw.Time(row.UpdatedAt)),
        new("description", "Description", ColumnKind.Text, row => row.Description ?? string.Empty),
        new("author", "Author", ColumnKind.Text, row => row.Author ?? string.Empty),
        new("tags", "Tags", ColumnKind.Text, row => row.Tags ?? string.Empty),
    ];

    private static readonly TableView<EncoderProfileRow> View =
        new(MediaPermissionKeys.EncoderManage, Columns, row => row.Id, ByName, Delete);

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<EncodingPreset>]
    public Task<NMDataTable?> Profiles([FromBody] EncoderProfilesRequest? request) =>
        ActionTableOf(View, async () => await queries.Profiles(request?.Tag, settings.RowLimit, Aborted), request);
}
