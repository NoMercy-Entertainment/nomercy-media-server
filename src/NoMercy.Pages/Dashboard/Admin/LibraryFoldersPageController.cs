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
using NoMercy.Database.Models.Libraries;
using NoMercy.Database.Queries.Dashboard;
using NoMercy.Database.Queries.Libraries;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Forms;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Rune;
using FolderStatus = (NoMercy.Database.Queries.Dashboard.LibraryFolderRow Folder, bool Available);

namespace NoMercy.Pages.Dashboard.Admin;

/// <summary>The folders one library reads, each with the driver that holds it. Only a caller who manages libraries reads them.</summary>
[Authorize(Policy = MediaPermissionKeys.LibraryManage)]
[Tags("Dashboard Libraries")]
[Page("pages/dashboard/libraries/{libraryId}", Title = "dashboard.libraries.folders")]
public class LibraryFoldersPageController(
    AdminDetailQueries queries,
    ILibraryFormWrites writes,
    ILibraryContentWrites content,
    IDriverWrites drivers,
    ILibraryFolderAvailability availability
) : ActionTablePage<FolderStatus, LibraryFoldersPageController>
{
    public const string AddContentId = "add-content";
    public const string RemoveFolder = "remove-folder";
    public const string AddFolderId = "add-folder";
    private const char Divider = '|';
    private const string AvailableLabel = "common.available";

    private static readonly TableSort ByPath = new() { Key = "path", Descending = false };

    private static readonly IReadOnlyList<Column<FolderStatus>> Columns =
    [
        new("path", "dashboard.libraries.path", ColumnKind.Text, row => row.Folder.Path),
        new("driver", "dashboard.storage.driver", ColumnKind.Text, row => row.Folder.Driver),
        new("available", AvailableLabel, ColumnKind.State, row => Raw.Flag(row.Available)),
    ];

    protected override string RowPrefix => "folder_";

    protected override Change ActionChange { get; } = Change.Of<Library>();

    protected override IReadOnlyList<RowAction<FolderStatus>> Actions =>
        [
            new(
                RemoveFolder,
                "dashboard.libraries.remove_folder",
                MediaPermissionKeys.LibraryManage,
                async (key, ct) =>
                {
                    string[] parts = key.Split(Divider, 2);
                    (
                        await writes.RemoveFolder(
                            RowKeys.UlidOf(parts[0]),
                            RowKeys.UlidOf(parts[^1]),
                            ct
                        )
                    ).OrThrow();
                }
            ),
        ];

    [Slot]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    public Task<NMDataTable?> Folders(Ulid libraryId, [FromBody] TableSort? sort) =>
        OnRoute(libraryId)
            .ActionTableOf(
                MediaPermissionKeys.LibraryManage,
                async () => await FolderStatusesAsync(libraryId, Aborted),
                Columns,
                row => libraryId + Divider.ToString() + row.Folder.Id,
                sort,
                ByPath,
                RemoveFolder
            );

    private async Task<FolderStatus[]> FolderStatusesAsync(
        Ulid libraryId,
        CancellationToken cancellationToken
    )
    {
        List<LibraryFolderRow> folders = await queries.LibraryFolders(libraryId, cancellationToken);
        return await Task.WhenAll(
            folders.Select(folder => FolderStatusAsync(folder, cancellationToken))
        );
    }

    private async Task<FolderStatus> FolderStatusAsync(
        LibraryFolderRow folder,
        CancellationToken cancellationToken
    )
    {
        bool available = await availability.IsPresentAsync(
            folderId: folder.Id,
            driverId: folder.DriverId,
            path: folder.Path,
            cancellationToken: cancellationToken
        );
        return (folder, available);
    }

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public async Task<NMContainer?> AddContent(Ulid libraryId) =>
        FormFields.Form(
            "dashboard.libraries.add_folder",
            UiActions.Request<LibraryFoldersPageController>(
                AddFolderId,
                nameof(AddFolder),
                null,
                libraryId
            ),
            FormFields.Text("folder_path", "dashboard.libraries.folder_path"),
            FormFields.Choice(
                "folder_driver_id",
                "dashboard.libraries.folder_driver",
                ManageForms.DriverOptions(await drivers.List(Aborted))
            )
        );

    // The folder is picked by its path and driver; the file is typed, as the old route took it.
    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<Library>]
    public async Task<NMContainer?> AddFiles(Ulid libraryId)
    {
        if (!ClientInfo.Account.Can(MediaPermissionKeys.LibraryManage))
            return null;

        List<LibraryFolderRow> folders = await queries.LibraryFolders(libraryId, Aborted);

        return FormFields.Form(
            "dashboard.libraries.add_content",
            UiActions.Request<LibraryFoldersPageController>(
                AddContentId,
                nameof(AddContentFile),
                null,
                libraryId
            ),
            FormFields.Choice(
                "content_folder_id",
                "common.folder",
                folders.Select(folder => (folder.Id.ToString(), $"{folder.Path} ({folder.Driver})"))
            ),
            FormFields.Text("content_path", "dashboard.libraries.content_path"),
            FormFields.Number("content_match", "dashboard.libraries.tmdb_id_or_match")
        );
    }

    [HttpPost("content")]
    public async Task<WriteAnswer> AddContentFile(Ulid libraryId, [FromBody] ContentForm form)
    {
        (await content.Add(form.ToNewContent(libraryId), Aborted)).OrThrow();
        return await Changed("dashboard.libraries.content_added");
    }

    [HttpPost("folders")]
    public async Task<WriteAnswer> AddFolder(Ulid libraryId, [FromBody] FolderForm form)
    {
        (await writes.AddFolder(libraryId, form.ToNewFolder(), Aborted)).OrThrow();
        return await Changed("dashboard.libraries.folder_added");
    }
}
