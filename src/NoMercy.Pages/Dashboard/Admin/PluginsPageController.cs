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
using NoMercy.PluginSdk.Abstractions;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Admin;

/// <summary>The plugins installed on this server. Only a caller who manages plugins reads them.</summary>
[Authorize(Policy = MediaPermissionKeys.PluginsManage)]
[Tags("Dashboard Plugins")]
[Page("pages/dashboard/plugins", Title = "Plugins")]
public class PluginsPageController(IPluginManager plugins) : DashboardPage
{
    private static readonly TableSort ByName = new() { Key = "name", Descending = false };

    private static readonly IReadOnlyList<Column<PluginInfo>> Columns =
    [
        new("name", "Name", ColumnKind.Text, row => row.Name),
        new("version", "Version", ColumnKind.Text, row => row.Version.ToString()),
        new("status", "Status", ColumnKind.State, row => row.Status.ToString()),
        new("author", "Author", ColumnKind.Text, row => row.Author ?? string.Empty),
        new("approval", "Waiting for approval", ColumnKind.Text, row => row.ApprovalReason ?? string.Empty),
        new("trusted", "Trusted", ColumnKind.State, row => Raw.Flag(row.Trusted)),
        new("verified", "Verified", ColumnKind.State, row => Raw.Flag(row.Verified)),
    ];

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<PluginInfo>]
    public Task<NMDataTable?> Plugins([FromBody] TableSort? sort) =>
        TableOf(
            MediaPermissionKeys.PluginsManage,
            () => Task.FromResult<IEnumerable<PluginInfo>>(plugins.GetInstalledPlugins()),
            Columns,
            row => $"plugin_{row.Id}",
            sort,
            ByName
        );
}
