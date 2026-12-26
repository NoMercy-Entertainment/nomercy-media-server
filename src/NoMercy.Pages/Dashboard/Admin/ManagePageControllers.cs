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
using NoMercy.Pages.Dashboard.Forms;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Pages.Media.Cards;
using NoMercy.Problems;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Admin;

/// <summary>The users of this server and what each may do. Only a caller who manages users reads them.</summary>
[Authorize(Policy = MediaPermissionKeys.UsersManage)]
[Tags("Dashboard Users")]
[Page("pages/dashboard/users", Title = "nav.users")]
public class UsersPageController(AdminQueries queries, IUserWrites writes)
    : ActionTablePage<UserRow, UsersPageController>
{
    public const string SetPermission = "set-permission";
    public const string CreateId = "create-user";
    private static readonly TableSort ByName = new() { Key = "name", Descending = false };

    protected override string RowPrefix => "user_";

    protected override Change ActionChange => Change.Of<User>();

    protected override IReadOnlyList<RowAction<UserRow>> Actions =>
        [
            RowAction<UserRow>.WithValue(
                SetPermission,
                "dashboard.users.change_permission",
                MediaPermissionKeys.UsersPermissions,
                async (key, value, ct) =>
                    (
                        await writes.SetPermission(
                            RowKeys.GuidOf(key),
                            new(
                                ClientInfo.Account.UserId(),
                                ClientInfo.Account.Can(MediaPermissionKeys.UsersManage)
                            ),
                            PermissionValue.Name(value),
                            PermissionValue.IsOn(value),
                            ct
                        )
                    ).OrThrow()
            ),
        ];

    private static readonly IReadOnlyList<Column<UserRow>> Columns =
    [
        new("name", "common.name", ColumnKind.Text, row => row.Name),
        new("email", "common.email", ColumnKind.Text, row => row.Email),
        new("owner", "dashboard.users.owner", ColumnKind.State, row => Raw.Flag(row.Owner)),
        new("manage", "dashboard.users.manager", ColumnKind.State, row => Raw.Flag(row.Manage)),
        new("allowed", "dashboard.users.allowed", ColumnKind.State, row => Raw.Flag(row.Allowed)),
        new("all_libraries", "dashboard.users.all_libraries", ColumnKind.State, row =>
            Raw.Flag(row.AllLibraries)
        ),
        new("libraries", "nav.libraries", ColumnKind.Number, row => Raw.Number(row.LibraryCount)),
    ];

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<User>]
    public Task<NMDataTable?> Users([FromBody] TableSort? sort) =>
        ActionTableOf(
            MediaPermissionKeys.UsersManage,
            async () => await queries.Users(Aborted),
            Columns,
            row => row.Id,
            sort,
            ByName,
            SetPermission
        );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public async Task<NMContainer?> NewUserForm()
    {
        List<LibraryRow> libraries = await queries.Libraries(ClientInfo.Account.UserId(), Aborted);

        return ManageForms.NewUser(
            UiActions.Request<UsersPageController>(CreateId, nameof(Create)),
            libraries.Select(library => (library.Id.ToString(), library.Title))
        );
    }

    [HttpPost("create")]
    public async Task<WriteAnswer> Create([FromBody] UserForm form)
    {
        WriteResult<string> result = await writes.Create(
            ClientInfo.Account.UserId(),
            form.ToNewUser(),
            Aborted
        );
        result.OrThrow();
        return await Changed(Words.Verbatim(result.Message));
    }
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
[Page("pages/dashboard/inbox", Title = "nav.inbox")]
public class InboxPageController(
    AdminQueries queries,
    DashboardTableSettings settings,
    IInboxWrites writes
) : ActionTablePage<InboxRow, InboxPageController>
{
    public const string Dismiss = "dismiss";
    public const string Assign = "assign";

    internal static readonly TableSort Newest = new() { Key = "created_at", Descending = true };

    protected override string RowPrefix => "inbox_";

    protected override Change ActionChange => Change.Of<InboxItem>();

    protected override IReadOnlyList<RowAction<InboxRow>> Actions =>
        [
            new(
                Dismiss,
                "dashboard.inbox.dismiss",
                MediaPermissionKeys.LibraryManage,
                async (key, ct) =>
                    RowKeys.Found(
                        await writes.Dismiss(RowKeys.UlidOf(key), ct),
                        "Inbox item not found"
                    )
            ),
            RowAction<InboxRow>.WithValue(
                Assign,
                "dashboard.inbox.assign_to_library",
                MediaPermissionKeys.LibraryManage,
                async (key, value, ct) =>
                    (
                        await writes.AssignToLibrary(RowKeys.UlidOf(key), RowKeys.UlidOf(value), ct)
                    ).OrThrow()
            ),
        ];

    /// <summary>The libraries an item can go to: the value of the assign action is the id of one of them.</summary>
    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    public async Task<NMChoiceField?> Targets()
    {
        if (!ClientInfo.Account.Can(MediaPermissionKeys.LibraryManage))
            return null;

        List<LibraryRow> libraries = await queries.Libraries(ClientInfo.Account.UserId(), Aborted);
        return FormFields.Choice(
            Assign,
            "dashboard.inbox.assign_to_library",
            libraries.Select(library => (library.Id.ToString()!, library.Title))
        );
    }

    internal static readonly IReadOnlyList<Column<InboxRow>> Columns =
    [
        new("source", "dashboard.inbox.source", ColumnKind.Text, row => row.SourcePath),
        new("type", "common.type", ColumnKind.Text, row => row.DetectedType),
        new("confidence", "common.confidence", ColumnKind.Text, row => row.Confidence),
        new("status", "common.status", ColumnKind.State, row => row.Status),
        new("error", "common.error", ColumnKind.Text, row => row.Error ?? string.Empty),
        new("created_at", "dashboard.inbox.found", ColumnKind.Time, row => Raw.Time(row.CreatedAt)),
        new("updated_at", "common.updated", ColumnKind.Time, row => Raw.Time(row.UpdatedAt)),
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
            Dismiss,
            Assign
        );
}

/// <summary>The libraries of the caller, as the old libraries page listed them. Only a caller who manages libraries reads them.</summary>
[Authorize(Policy = MediaPermissionKeys.LibraryManage)]
[Tags("Dashboard Libraries")]
[Page("pages/dashboard/libraries", Title = "nav.libraries")]
public class LibrariesPageController(
    AdminQueries queries,
    ILibraryWrites writes,
    ILibraryFormWrites forms,
    IDriverWrites driverWrites,
    AdminDetailQueries details
) : ActionTablePage<LibraryRow, LibrariesPageController>
{
    public const string CreateId = "create-library";
    public const string AddFolderId = "add-folder";
    public const string RemoveFolderId = "remove-folder";
    public const string MoveId = "move-item";

    private static readonly (string Value, Text Label)[] Types =
    [
        ("movie", "dashboard.libraries.movies"),
        ("tv", "dashboard.libraries.tv_shows"),
        ("anime", "dashboard.libraries.anime"),
        ("music", "nav.music"),
    ];

    public const string Rescan = "rescan";
    public const string Refresh = "refresh";
    public const string ScanNew = "scan-new";
    public const string Sort = "sort";
    private const string Missing = "Library not found";

    private static readonly TableSort ByOrder = new() { Key = "order", Descending = false };

    protected override string RowPrefix => "library_";

    protected override Change ActionChange => Change.Of<Library>();

    protected override IReadOnlyList<RowAction<LibraryRow>> Actions =>
        [
            new(
                Rescan,
                TitleActions.RescanTitle,
                MediaPermissionKeys.LibraryManage,
                async (key, ct) =>
                    RowKeys.Found(await writes.Rescan(RowKeys.UlidOf(key), ct), Missing)
            ),
            new(
                Refresh,
                TitleActions.RefreshTitle,
                MediaPermissionKeys.LibraryManage,
                async (key, ct) =>
                    RowKeys.Found(await writes.Refresh(RowKeys.UlidOf(key), ct), Missing)
            ),
            new(
                ScanNew,
                "dashboard.libraries.scan_for_new",
                MediaPermissionKeys.LibraryManage,
                async (key, ct) =>
                    RowKeys.Found(await writes.ScanNew(RowKeys.UlidOf(key), ct), Missing)
            ),
            RowAction<LibraryRow>.Position(
                Sort,
                MediaPermissionKeys.LibraryManage,
                writes.SetOrder,
                Missing
            ),
        ];

    private static readonly IReadOnlyList<Column<LibraryRow>> Columns =
    [
        new("title", "common.title", ColumnKind.Text, row => row.Title),
        new("type", "common.type", ColumnKind.Text, row => row.Type),
        new("folders", "common.folders", ColumnKind.Number, row => Raw.Number(row.FolderCount)),
        new("refresh", "dashboard.libraries.refresh_interval", ColumnKind.Number, row =>
            Raw.Number(row.AutoRefreshInterval)
        ),
        new("realtime", "dashboard.libraries.realtime", ColumnKind.State, row =>
            Raw.Flag(row.Realtime)
        ),
        new("auto_encode", "dashboard.libraries.encode_on_scan", ColumnKind.State, row =>
            Raw.Flag(row.AutoEncodeOnScan)
        ),
        new("created_at", "common.created", ColumnKind.Time, row => Raw.Time(row.CreatedAt)),
        new("order", "common.order", ColumnKind.Number, row => Raw.Number(row.Order ?? 0)),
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
            ScanNew,
            Sort
        );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public async Task<NMContainer?> Forms()
    {
        (string, string)[] libraries = await LibraryOptions();
        (string, string)[] drivers = ManageForms
            .DriverOptions(await driverWrites.List(Aborted))
            .ToArray();
        (string, string)[] folders = ManageForms
            .FolderOptions(await details.AllFolders(Aborted))
            .ToArray();

        return new NMContainer().WithItems([
            ManageForms.NewLibrary(
                UiActions.Request<LibrariesPageController>(CreateId, nameof(Create)),
                Types,
                drivers
            ),
            ManageForms.AddFolder(
                UiActions.Request<LibrariesPageController>(AddFolderId, nameof(AddFolder)),
                libraries,
                drivers
            ),
            ManageForms.RemoveFolder(
                UiActions.Request<LibrariesPageController>(RemoveFolderId, nameof(RemoveFolder)),
                libraries,
                folders
            ),
            ManageForms.MoveItem(
                UiActions.Request<LibrariesPageController>(MoveId, nameof(Move)),
                folders
            ),
        ]);
    }

    private async Task<(string, string)[]> LibraryOptions() =>
        [
            .. (await queries.Libraries(ClientInfo.Account.UserId(), Aborted)).Select(library =>
                (library.Id.ToString(), library.Title)
            ),
        ];

    [HttpPost("create")]
    public async Task<WriteAnswer> Create([FromBody] LibraryForm form)
    {
        WriteResult<Library> result = await forms.Create(
            form.ToNewLibrary(),
            ClientInfo.Account.UserId(),
            Aborted
        );
        result.OrThrow();
        return await Changed(Words.Verbatim(result.Message));
    }

    [HttpPost("folders")]
    public async Task<WriteAnswer> AddFolder([FromBody] FolderForm form)
    {
        WriteResult<FolderLibrary> result = await forms.AddFolder(
            form.Library,
            form.ToNewFolder(),
            Aborted
        );
        result.OrThrow();
        return await Changed(Words.Verbatim(result.Message));
    }

    [HttpPost("folders/remove")]
    public async Task<WriteAnswer> RemoveFolder([FromBody] FolderRemovalForm form)
    {
        WriteResult<string> result = await forms.RemoveFolder(
            RowKeys.UlidOf(FormFields.Required(form.LibraryId, "remove_library_id")),
            RowKeys.UlidOf(FormFields.Required(form.FolderId, "remove_folder_id")),
            Aborted
        );
        result.OrThrow();
        return await Changed(Words.Verbatim(result.Message));
    }

    [HttpPost("move")]
    public async Task<WriteAnswer> Move([FromBody] MoveForm form)
    {
        WriteResult<string> result = await forms.Move(
            FormFields.Required(form.ItemId, "item_id"),
            RowKeys.UlidOf(FormFields.Required(form.FolderId, "move_folder_id")),
            Aborted
        );
        result.OrThrow();
        return await Changed(Words.Verbatim(result.Message));
    }
}

/// <summary>The specials in the order the owner set. Only a caller who manages specials reads them.</summary>
[Authorize(Policy = MediaPermissionKeys.SpecialsManage)]
[Tags("Dashboard Specials")]
[Page("pages/dashboard/specials", Title = "library.base.specials")]
public class SpecialsPageController(AdminQueries queries, ISpecialWrites writes)
    : ActionTablePage<SpecialRow, SpecialsPageController>
{
    public const string Delete = "delete";
    public const string Rescan = "rescan";
    public const string Sort = "sort";
    public const string CreateId = "create-special";
    private const string Missing = "Special not found";

    private static readonly TableSort ByOrder = new() { Key = "order", Descending = false };

    protected override string RowPrefix => "special_";

    protected override Change ActionChange => Change.Of<Special>();

    protected override IReadOnlyList<RowAction<SpecialRow>> Actions =>
        [
            new(
                Delete,
                "dashboard.specials.delete_special",
                MediaPermissionKeys.SpecialsManage,
                async (key, ct) =>
                    RowKeys.Found(await writes.Delete(RowKeys.UlidOf(key), ct), Missing)
            ),
            new(
                Rescan,
                TitleActions.RescanTitle,
                MediaPermissionKeys.SpecialsManage,
                async (key, ct) =>
                    RowKeys.Found(await writes.Rescan(RowKeys.UlidOf(key), ct), Missing)
            ),
            RowAction<SpecialRow>.Position(
                Sort,
                MediaPermissionKeys.SpecialsManage,
                writes.SetOrder,
                Missing
            ),
        ];

    private static readonly IReadOnlyList<Column<SpecialRow>> Columns =
    [
        new("title", "common.title", ColumnKind.Text, row => row.Title),
        new("creator", "dashboard.specials.creator", ColumnKind.Text, row =>
            row.Creator ?? string.Empty
        ),
        new("created_at", "common.created", ColumnKind.Time, row => Raw.Time(row.CreatedAt)),
        new("order", "common.order", ColumnKind.Number, row => Raw.Number(row.Order)),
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
            Rescan,
            Sort
        );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public Task<NMContainer?> NewSpecialForm() =>
        Task.FromResult<NMContainer?>(
            ManageForms.NewSpecial(
                UiActions.Request<SpecialsPageController>(CreateId, nameof(Create))
            )
        );

    [HttpPost("create")]
    public async Task<WriteAnswer> Create()
    {
        WriteResult<Special> result = await writes.Create(ClientInfo.Account.UserId(), Aborted);
        result.OrThrow();
        return await Changed(Words.Verbatim(result.Message));
    }
}
