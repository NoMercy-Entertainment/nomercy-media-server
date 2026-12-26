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
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Admin;

/// <summary>The titles a reclaim scan found, beside GET /dashboard/reclaim. Reading only: nothing is scanned, moved or deleted here.</summary>
[Authorize(Policy = MediaPermissionKeys.ReclaimManage)]
[Tags("Dashboard Reclaim")]
[Page("pages/dashboard/reclaim", Title = "dashboard.reclaim.title")]
public class ReclaimPageController(IReclaimSource reclaim, DashboardTableSettings settings)
    : DashboardPage
{
    public const string StatusLabel = "dashboard.reclaim.scan_status";
    public const string LastScannedLabel = "dashboard.reclaim.last_scanned";
    public const string ReclaimableLabel = "dashboard.reclaim.total";
    public const string ItemCountLabel = "dashboard.reclaim.titles_found";
    public const string JunkCountLabel = "dashboard.reclaim.partial_files";
    public const string JunkBytesLabel = "dashboard.reclaim.partial_files_size";

    private static readonly TableSort Biggest = new() { Key = "reclaimable", Descending = true };

    private static readonly IReadOnlyList<Column<ReclaimRow>> Columns =
    [
        new("title", "common.title", ColumnKind.Text, row => row.Title),
        new("media_type", "common.type", ColumnKind.Text, row => row.MediaType),
        new("kind", "common.kind", ColumnKind.Text, row => row.Kind),
        new("folder", "common.folder", ColumnKind.Text, row => row.Folder),
        new("served_copy", "dashboard.reclaim.served_copy", ColumnKind.Text, row => row.ServedCopy),
        new("targets", "dashboard.reclaim.files", ColumnKind.Number, row =>
            Raw.Number(row.TargetCount)
        ),
        new("reclaimable", "dashboard.reclaim.reclaimable", ColumnKind.Size, row =>
            Raw.Number(row.ReclaimableBytes)
        ),
    ];

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    [Words(
        StatusLabel,
        LastScannedLabel,
        ReclaimableLabel,
        ItemCountLabel,
        JunkCountLabel,
        JunkBytesLabel
    )]
    public Task<NMDataTable?> Items([FromBody] TableSort? sort) =>
        TableOf(
            MediaPermissionKeys.ReclaimManage,
            () => Task.FromResult(reclaim.Items().Take(settings.RowLimit)),
            Columns,
            row => $"reclaim_{row.Id}",
            sort,
            Biggest,
            summary: () => Task.FromResult(Summary(reclaim.Summary()))
        );

    private static IReadOnlyList<DataTableSummary> Summary(ReclaimSummary scan) =>
        TableSummary.From(
            TableSummary.Text("status", StatusLabel, scan.Status),
            TableSummary.Date("last_scanned_at", LastScannedLabel, scan.LastScannedAt),
            TableSummary.Bytes(
                "total_reclaimable_bytes",
                ReclaimableLabel,
                scan.TotalReclaimableBytes
            ),
            TableSummary.Count("item_count", ItemCountLabel, scan.ItemCount),
            TableSummary.Count("partial_junk_count", JunkCountLabel, scan.PartialJunkCount),
            TableSummary.Bytes(
                "total_partial_junk_bytes",
                JunkBytesLabel,
                scan.TotalPartialJunkBytes
            )
        );
}
