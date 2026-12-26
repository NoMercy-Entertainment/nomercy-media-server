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
using NoMercy.Database.Models.Users;
using NoMercy.Database.Queries.Dashboard;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Pages.Texts;
using NoMercy.Problems;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Admin;

/// <summary>What one user may do: a row per switch, and per library. Only a caller who manages permissions reads it.</summary>
[Authorize(Policy = MediaPermissionKeys.UsersPermissions)]
[Tags("Dashboard Users")]
[Page("pages/dashboard/users/{userId}", Title = "dashboard.users.permissions")]
public class UserPermissionsPageController(AdminDetailQueries queries, IUserWrites writes)
    : ActionTablePage<PermissionRow, UserPermissionsPageController>
{
    public const string Enable = "enable";
    public const string Disable = "disable";
    private const char Divider = '|';

    private static readonly TableSort InOrder = new() { Key = "permission", Descending = false };

    protected override string RowPrefix => "permission_";

    protected override Change ActionChange { get; } = Change.Of<User>();

    protected override IReadOnlyList<RowAction<PermissionRow>> Actions =>
        [
            Switch(Enable, "dashboard.users.allow", on: true),
            Switch(Disable, "common.revoke", on: false),
        ];

    private RowAction<PermissionRow> Switch(string key, Text label, bool on) =>
        new(
            key,
            label,
            MediaPermissionKeys.UsersPermissions,
            async (row, ct) => (await Set(row, on, ct)).OrThrow(),
            applies => applies.On != on
        );

    private Task<PermissionOutcome> Set(string row, bool on, CancellationToken ct)
    {
        string[] parts = row.Split(Divider, 2);

        return writes.SetPermission(
            RowKeys.GuidOf(parts[0]),
            new(
                ClientInfo.Account.UserId(),
                ClientInfo.Account.Can(MediaPermissionKeys.UsersManage)
            ),
            parts switch
            {
                [_, string name] => name,
                _ => throw RowKeys.NoValue(),
            },
            on,
            ct
        );
    }

    private static IReadOnlyList<Column<PermissionRow>> Columns(ViewerTexts texts) =>
        [
            new("permission", "dashboard.users.permission", ColumnKind.Text, row =>
                Word(row, texts)
            ),
            new("allowed", "dashboard.users.allowed", ColumnKind.State, row => Raw.Flag(row.On)),
        ];

    // A switch carries its fixed name, a library row the library's own name.
    private static string Word(PermissionRow row, ViewerTexts texts) =>
        row.Permission switch
        {
            "allowed" => texts.Of("dashboard.users.allowed"),
            "optical_access" => texts.Of("dashboard.users.optical_access"),
            "audio_transcoding" => texts.Of("dashboard.users.audio_transcoding"),
            "video_transcoding" => texts.Of("dashboard.users.video_transcoding"),
            "no_transcoding" => texts.Of("dashboard.users.no_transcoding"),
            "manage" => texts.Of("dashboard.users.manager"),
            _ => row.Label,
        };

    [Slot]
    [UpdateOn(When.PageLoad), UpdateOn<User>]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    public Task<NMDataTable?> Permissions(Guid userId, [FromBody] TableSort? sort) =>
        OnRoute(userId)
            .ActionTableOf(
                MediaPermissionKeys.UsersPermissions,
                async () => await queries.UserPermissions(userId, Aborted) ?? [],
                Columns(Texts),
                row => row.UserId + Divider.ToString() + row.Permission,
                sort,
                InOrder,
                Enable,
                Disable
            );
}
