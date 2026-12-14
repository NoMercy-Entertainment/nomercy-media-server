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
using NoMercy.Database.Models.Encoder;
using NoMercy.Database.Models.Media;
using NoMercy.Database.Queries.Dashboard;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Pages.Media;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Encoding;

/// <summary>The encodes that finished, newest first. Only a caller who manages the encoder reads them.</summary>
[Authorize(Policy = MediaPermissionKeys.EncoderManage)]
[Tags("Dashboard Encoding History")]
[Page("pages/dashboard/encoding-history", Title = "Encoding history")]
public class EncodingHistoryPageController(EncodingQueries queries, DashboardTableSettings settings)
    : MediaPage
{
    private static readonly TableSort Newest = new() { Key = "created_at", Descending = true };

    private static readonly IReadOnlyList<Column<EncodingHistoryRow>> Columns =
    [
        new("input", "Input", ColumnKind.Text, row => row.InputPath),
        new("profile", "Profile", ColumnKind.Text, row => row.ProfileName),
        new("encoder", "Encoder", ColumnKind.Text, row => row.EncoderUsed),
        new("gpu", "GPU", ColumnKind.Text, row => row.GpuUsed ?? string.Empty),
        new("duration", "Duration", ColumnKind.Duration, row => Raw.Number(row.DurationSeconds)),
        new("input_size", "Input size", ColumnKind.Size, row => Raw.Number(row.InputSizeBytes)),
        new("output_size", "Output size", ColumnKind.Size, row => Raw.Number(row.OutputSizeBytes)),
        new("ratio", "Ratio", ColumnKind.Number, row => Raw.Number(row.CompressionRatio)),
        new("speed", "Speed", ColumnKind.Number, row => Raw.Number(row.AverageSpeed)),
        new("fps", "FPS", ColumnKind.Number, row => Raw.Number(row.AverageFps)),
        new("created_at", "Finished", ColumnKind.Time, row => Raw.Time(row.CreatedAt)),
    ];

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<EncodingHistory>]
    public async Task<NMDataTable?> History([FromBody] TableSort? sort)
    {
        if (!ClientInfo.Account.Can(MediaPermissionKeys.EncoderManage))
            return null;

        List<EncodingHistoryRow> rows = await queries.History(settings.RowLimit, Aborted);

        return DashboardTable.Build(
            Columns,
            rows,
            row => row.Id.ToString(),
            _ => null,
            sort,
            Newest
        );
    }
}

/// <summary>The encodes that stopped short. Only a caller who manages tasks reads them.</summary>
[Authorize(Policy = MediaPermissionKeys.TasksManage)]
[Tags("Dashboard Incomplete Encodes")]
[Page("pages/dashboard/incomplete-encodes", Title = "Incomplete encodes")]
public class IncompleteEncodesPageController(
    EncodingQueries queries,
    DashboardTableSettings settings,
    IIncompleteEncodeWrites writes
) : ActionTablePage<IncompleteEncodeRow, IncompleteEncodesPageController>
{
    public const string Delete = "delete";
    public const string Retry = "retry";

    private static readonly TableSort LastSeen = new() { Key = "last_seen_at", Descending = true };

    protected override string RowPrefix => "incomplete_";

    protected override Change ActionChange => Change.Of<IncompleteEncode>();

    protected override IReadOnlyList<RowAction<IncompleteEncodeRow>> Actions =>
        [
            new(Delete, "Remove record", MediaPermissionKeys.TasksManage, async (key, ct) =>
                RowKeys.Found(
                    await writes.Delete(RowKeys.IntOf(key), ct),
                    "Incomplete encode record not found"
                )
            ),
            new(Retry, "Retry encode", MediaPermissionKeys.TasksManage, async (key, ct) =>
                (await writes.Retry(RowKeys.IntOf(key), ct)).ThrowUnlessQueued()
            ),
        ];

    private static readonly IReadOnlyList<Column<IncompleteEncodeRow>> Columns =
    [
        new("title", "Title", ColumnKind.Text, row => row.Title),
        new("media_id", "Media", ColumnKind.Number, row => Raw.Number(row.MediaId)),
        new("missing", "Missing renditions", ColumnKind.Text, row => row.MissingRenditions),
        new("attempts", "Attempts", ColumnKind.Number, row => Raw.Number(row.AttemptsMade)),
        new("last_error", "Last error", ColumnKind.Text, row => row.LastError ?? string.Empty),
        new("last_seen_at", "Last seen", ColumnKind.Time, row => Raw.Time(row.LastSeenAt)),
    ];

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<IncompleteEncode>]
    public Task<NMDataTable?> Incomplete([FromBody] TableSort? sort) =>
        ActionTableOf(
            MediaPermissionKeys.TasksManage,
            async () => await queries.Incomplete(settings.RowLimit, Aborted),
            Columns,
            row => row.Id,
            sort,
            LastSeen,
            Delete,
            Retry
        );
}
