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

using Microsoft.AspNetCore.Mvc;
using NoMercy.Authorization;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.PluginPages;

/// <summary>What the repositories offer. An install runs every check of the old install route.</summary>
[Page("pages/dashboard/plugins/catalogue", Title = "dashboard.plugins.catalogue")]
public class PluginCataloguePageController(
    IPluginRepository repository,
    IPluginManager plugins,
    IPluginInstallWrites installs
) : PluginTablePage<PluginRepositoryEntry, PluginCataloguePageController>
{
    public const string Install = "install";
    public const string InstallVersion = "install-version";

    protected override string RowPrefix => "plugin_";

    protected override Change ActionChange => Change.Of<PluginInfo>();

    protected override IReadOnlyList<RowAction<PluginRepositoryEntry>> Actions =>
        [
            Manage(Install, "dashboard.plugins.install_latest", (key, ct) => Run(key, null, ct)),
            RowAction<PluginRepositoryEntry>.WithValue(
                InstallVersion,
                "dashboard.plugins.install_version",
                MediaPermissionKeys.PluginsManage,
                (key, version, ct) => Run(key, version, ct)
            ),
        ];

    private async Task Run(string key, string? version, CancellationToken ct) =>
        (await installs.Install(RowKeys.UlidOf(key), version, ct)).Ensure();

    private IReadOnlyList<Column<PluginRepositoryEntry>> Columns =>
        [
            new("name", "common.name", ColumnKind.Text, row => row.Name),
            new("description", "common.description", ColumnKind.Text, row => row.Description),
            new("author", "common.author", ColumnKind.Text, row => row.Author ?? string.Empty),
            new("latest", "dashboard.plugins.latest_version", ColumnKind.Text, row =>
                installs.Latest(row)?.Version ?? string.Empty
            ),
            new("installed", "dashboard.plugins.installed_version", ColumnKind.Text, row =>
                InstalledVersion(row.Id)
            ),
        ];

    private string InstalledVersion(Ulid id) =>
        plugins.GetInstalledPlugins().FirstOrDefault(plugin => plugin.Id == id)?.VersionLabel
        ?? string.Empty;

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<PluginInfo>, UpdateOn<PluginRepositoryInfo>]
    public Task<NMDataTable?> Catalogue([FromBody] TableSort? sort) =>
        ActionTableOf(
            MediaPermissionKeys.PluginsManage,
            () =>
                Task.FromResult<IEnumerable<PluginRepositoryEntry>>(
                    repository.GetAvailablePlugins()
                ),
            Columns,
            row => row.Id,
            sort,
            ByName,
            Install,
            InstallVersion
        );
}
