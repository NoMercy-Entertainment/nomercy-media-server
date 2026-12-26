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
using NoMercy.Authorization;
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Queries.Dashboard;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Admin;

/// <summary>One inbox item and the titles the scan proposed for it. Only a caller who manages libraries reads it.</summary>
[Authorize(Policy = MediaPermissionKeys.LibraryManage)]
[Tags("Dashboard Inbox")]
[Page("pages/dashboard/inbox/{id}", Title = "dashboard.inbox.item")]
public class InboxDetailPageController(AdminDetailQueries queries) : DashboardPage
{
    private static readonly TableSort BestScore = new() { Key = "score", Descending = true };

    private static readonly IReadOnlyList<Column<InboxCandidateRow>> Columns =
    [
        new("title", "common.title", ColumnKind.Text, row => row.Title),
        new("year", "common.year", ColumnKind.Number, row => Raw.Number(row.Year)),
        new("provider", "dashboard.inbox.provider", ColumnKind.Text, row => row.Provider),
        new("external_id", "dashboard.inbox.provider_id", ColumnKind.Text, row => row.ExternalId),
        new("score", "common.match", ColumnKind.Number, row => Raw.Number(row.Score)),
    ];

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn<InboxItem>, UpdateOn(When.PageLoad)]
    public Task<NMDataTable?> Item(Ulid id) =>
        Manage(() => OneItem(id), InboxPageController.Columns, ItemId, InboxPageController.Newest);

    private Task<NMDataTable?> Manage<T>(
        Func<Task<IEnumerable<T>>> rows,
        IReadOnlyList<Column<T>> columns,
        Func<T, string> id,
        TableSort fallback
    ) => TableOf(MediaPermissionKeys.LibraryManage, rows, columns, id, null, fallback);

    private static string ItemId(InboxRow row) => row.Id.ToString();

    private static string CandidateId(InboxCandidateRow row) => row.Provider + "_" + row.ExternalId;

    private Task<IEnumerable<InboxRow>> OneItem(Ulid id) =>
        OneOrNone(queries.InboxItem(id, Aborted));

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn<InboxItem>, UpdateOn(When.PageLoad)]
    public Task<NMDataTable?> Candidates(Ulid id) =>
        Manage(() => CandidatesOf(id), Columns, CandidateId, BestScore);

    private async Task<IEnumerable<InboxCandidateRow>> CandidatesOf(Ulid id) =>
        await queries.InboxCandidates(id, Aborted);
}
