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
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Models.TvShows;
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Dashboard;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Admin;

/// <summary>The users of this server and what each may do. Only a caller who manages users reads them.</summary>
[Authorize(Policy = MediaPermissionKeys.UsersManage)]
[Tags("Dashboard Users")]
[Page("pages/dashboard/users", Title = "Users")]
public class UsersPageController(AdminQueries queries) : DashboardPage
{
    private static readonly TableSort ByName = new() { Key = "name", Descending = false };

    private static readonly IReadOnlyList<Column<UserRow>> Columns =
    [
        new("name", "Name", ColumnKind.Text, row => row.Name),
        new("email", "Email", ColumnKind.Text, row => row.Email),
        new("owner", "Owner", ColumnKind.State, row => Raw.Flag(row.Owner)),
        new("manage", "Manager", ColumnKind.State, row => Raw.Flag(row.Manage)),
        new("allowed", "Allowed", ColumnKind.State, row => Raw.Flag(row.Allowed)),
        new("all_libraries", "All libraries", ColumnKind.State, row => Raw.Flag(row.AllLibraries)),
        new("libraries", "Libraries", ColumnKind.Number, row => Raw.Number(row.LibraryCount)),
    ];

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<User>]
    public Task<NMDataTable?> Users([FromBody] TableSort? sort) =>
        TableOf(
            MediaPermissionKeys.UsersManage,
            async () => await queries.Users(Aborted),
            Columns,
            row => $"user_{row.Id}",
            sort,
            ByName
        );
}

/// <summary>What a client sends to the inbox slot: the sort and the status to keep.</summary>
public sealed record InboxRequest : TableSort
{
    public const string StatusField = "status";

    [JsonProperty(StatusField)]
    public string? Status { get; init; }
}

/// <summary>The files the inbox found and has not placed yet. Only a caller who manages libraries reads them.</summary>
[Authorize(Policy = MediaPermissionKeys.LibraryManage)]
[Tags("Dashboard Inbox")]
[Page("pages/dashboard/inbox", Title = "Inbox")]
public class InboxPageController(
    AdminQueries queries,
    DashboardTableSettings settings,
    IInboxWrites writes
) : ActionTablePage<InboxRow, InboxPageController>
{
    public const string Dismiss = "dismiss";

    private static readonly TableSort Newest = new() { Key = "created_at", Descending = true };

    protected override string RowPrefix => "inbox_";

    protected override Change ActionChange => Change.Of<InboxItem>();

    protected override IReadOnlyList<RowAction<InboxRow>> Actions =>
        [
            new(Dismiss, "Dismiss", MediaPermissionKeys.LibraryManage, async (key, ct) =>
                RowKeys.Found(await writes.Dismiss(RowKeys.UlidOf(key), ct), "Inbox item not found")
            ),
        ];

    private static readonly IReadOnlyList<Column<InboxRow>> Columns =
    [
        new("source", "Source", ColumnKind.Text, row => row.SourcePath),
        new("type", "Type", ColumnKind.Text, row => row.DetectedType),
        new("confidence", "Confidence", ColumnKind.Text, row => row.Confidence),
        new("status", "Status", ColumnKind.State, row => row.Status),
        new("error", "Error", ColumnKind.Text, row => row.Error ?? string.Empty),
        new("created_at", "Found", ColumnKind.Time, row => Raw.Time(row.CreatedAt)),
        new("updated_at", "Updated", ColumnKind.Time, row => Raw.Time(row.UpdatedAt)),
    ];

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<InboxItem>]
    public Task<NMDataTable?> Items([FromBody] InboxRequest? request) =>
        ActionTableOf(
            MediaPermissionKeys.LibraryManage,
            async () => await queries.Inbox(request?.Status, settings.RowLimit, Aborted),
            Columns,
            row => row.Id,
            request,
            Newest,
            Dismiss
        );
}

/// <summary>The libraries of the caller, as the old libraries page listed them. Only a caller who manages libraries reads them.</summary>
[Authorize(Policy = MediaPermissionKeys.LibraryManage)]
[Tags("Dashboard Libraries")]
[Page("pages/dashboard/libraries", Title = "Libraries")]
public class LibrariesPageController(AdminQueries queries, ILibraryWrites writes)
    : ActionTablePage<LibraryRow, LibrariesPageController>
{
    public const string Rescan = "rescan";
    public const string Refresh = "refresh";
    public const string ScanNew = "scan-new";
    private const string Missing = "Library not found";

    private static readonly TableSort ByOrder = new() { Key = "order", Descending = false };

    protected override string RowPrefix => "library_";

    protected override Change ActionChange => Change.Of<Library>();

    protected override IReadOnlyList<RowAction<LibraryRow>> Actions =>
        [
            new(Rescan, "Rescan files", MediaPermissionKeys.LibraryManage, async (key, ct) =>
                RowKeys.Found(await writes.Rescan(RowKeys.UlidOf(key), ct), Missing)
            ),
            new(Refresh, "Refresh metadata", MediaPermissionKeys.LibraryManage, async (key, ct) =>
                RowKeys.Found(await writes.Refresh(RowKeys.UlidOf(key), ct), Missing)
            ),
            new(ScanNew, "Scan for new items", MediaPermissionKeys.LibraryManage, async (key, ct) =>
                RowKeys.Found(await writes.ScanNew(RowKeys.UlidOf(key), ct), Missing)
            ),
        ];

    private static readonly IReadOnlyList<Column<LibraryRow>> Columns =
    [
        new("title", "Title", ColumnKind.Text, row => row.Title),
        new("type", "Type", ColumnKind.Text, row => row.Type),
        new("folders", "Folders", ColumnKind.Number, row => Raw.Number(row.FolderCount)),
        new("refresh", "Refresh interval", ColumnKind.Number, row =>
            Raw.Number(row.AutoRefreshInterval)
        ),
        new("realtime", "Realtime", ColumnKind.State, row => Raw.Flag(row.Realtime)),
        new("auto_encode", "Encode on scan", ColumnKind.State, row =>
            Raw.Flag(row.AutoEncodeOnScan)
        ),
        new("created_at", "Created", ColumnKind.Time, row => Raw.Time(row.CreatedAt)),
        new("order", "Order", ColumnKind.Number, row => Raw.Number(row.Order ?? 0)),
    ];

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    public Task<NMDataTable?> Libraries([FromBody] TableSort? sort) =>
        ActionTableOf(
            MediaPermissionKeys.LibraryManage,
            async () => await queries.Libraries(ClientInfo.Account.UserId(), Aborted),
            Columns,
            row => row.Id,
            sort,
            ByOrder,
            Rescan,
            Refresh,
            ScanNew
        );
}

/// <summary>The specials in the order the owner set. Only a caller who manages specials reads them.</summary>
[Authorize(Policy = MediaPermissionKeys.SpecialsManage)]
[Tags("Dashboard Specials")]
[Page("pages/dashboard/specials", Title = "Specials")]
public class SpecialsPageController(AdminQueries queries, ISpecialWrites writes)
    : ActionTablePage<SpecialRow, SpecialsPageController>
{
    public const string Delete = "delete";
    public const string Rescan = "rescan";
    private const string Missing = "Special not found";

    private static readonly TableSort ByOrder = new() { Key = "order", Descending = false };

    protected override string RowPrefix => "special_";

    protected override Change ActionChange => Change.Of<Special>();

    protected override IReadOnlyList<RowAction<SpecialRow>> Actions =>
        [
            new(Delete, "Delete special", MediaPermissionKeys.SpecialsManage, async (key, ct) =>
                RowKeys.Found(await writes.Delete(RowKeys.UlidOf(key), ct), Missing)
            ),
            new(Rescan, "Rescan files", MediaPermissionKeys.SpecialsManage, async (key, ct) =>
                RowKeys.Found(await writes.Rescan(RowKeys.UlidOf(key), ct), Missing)
            ),
        ];

    private static readonly IReadOnlyList<Column<SpecialRow>> Columns =
    [
        new("title", "Title", ColumnKind.Text, row => row.Title),
        new("creator", "Creator", ColumnKind.Text, row => row.Creator ?? string.Empty),
        new("created_at", "Created", ColumnKind.Time, row => Raw.Time(row.CreatedAt)),
        new("order", "Order", ColumnKind.Number, row => Raw.Number(row.Order)),
    ];

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<Special>]
    public Task<NMDataTable?> Specials([FromBody] TableSort? sort) =>
        ActionTableOf(
            MediaPermissionKeys.SpecialsManage,
            async () => await queries.Specials(Aborted),
            Columns,
            row => row.Id,
            sort,
            ByOrder,
            Delete,
            Rescan
        );
}
