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

/// <summary>The backup sets of this server, beside GET /dashboard/backups. Only the owner reads them; the page loads once.</summary>
[Authorize(Policy = MediaPermissionKeys.BackupsManage)]
[Tags("Dashboard Backups")]
[Page("pages/dashboard/backups", Title = "Backups")]
public class BackupsPageController(IBackupSource backups, DashboardTableSettings settings)
    : DashboardPage
{
    public const string PendingRestoreLabel = "Restore waiting since";
    public const string LastRestoreLabel = "Last restore";

    private static readonly TableSort Newest = new() { Key = "created_at", Descending = true };

    private static readonly IReadOnlyList<Column<BackupRow>> Columns =
    [
        new("created_at", "Made", ColumnKind.Time, row => Raw.Time(row.CreatedAt)),
        new("reason", "Reason", ColumnKind.Text, row => row.Reason),
        new("server_version", "Version", ColumnKind.Text, row => row.ServerVersion),
        new("size", "Size", ColumnKind.Size, row => Raw.Number(row.SizeBytes)),
        new("databases", "Databases", ColumnKind.Number, row => Raw.Number(row.DatabaseCount)),
        new("config_files", "Settings files", ColumnKind.Number, row =>
            Raw.Number(row.ConfigFileCount)
        ),
    ];

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    [Words(PendingRestoreLabel, LastRestoreLabel)]
    public Task<NMDataTable?> Backups([FromBody] TableSort? sort) =>
        TableOf(
            MediaPermissionKeys.BackupsManage,
            async () => (await backups.List(Aborted)).Take(settings.RowLimit),
            Columns,
            row => $"backup_{row.Id}",
            sort,
            Newest,
            summary: Summary
        );

    private async Task<IReadOnlyList<DataTableSummary>> Summary()
    {
        BackupRestoreState state = await backups.RestoreState(Aborted);

        return TableSummary.From(
            TableSummary.Date("pending_restore", PendingRestoreLabel, state.PendingRequestedAt),
            TableSummary.Date("last_restore", LastRestoreLabel, state.LastFinishedAt)
        );
    }
}
