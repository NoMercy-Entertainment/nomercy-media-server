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
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.Problems;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Admin;

/// <summary>The plugins installed on this server. Only a caller who manages plugins reads them.</summary>
[Authorize(Policy = MediaPermissionKeys.PluginsManage)]
[Tags("Dashboard Plugins")]
[Page("pages/dashboard/plugins", Title = "nav.plugins")]
public class PluginsPageController(IPluginManager plugins, IPluginWrites writes)
    : ActionTablePage<PluginInfo, PluginsPageController>
{
    public const string Enable = "enable";
    public const string Disable = "disable";
    public const string Consent = "consent";
    private const string Awaiting = "This plugin is waiting for your approval";

    private static readonly TableSort ByName = new() { Key = "name", Descending = false };

    protected override string RowPrefix => "plugin_";

    protected override Change ActionChange => Change.Of<PluginInfo>();

    // A plugin waiting for approval is turned on by nothing but its approval, as on the old route.
    protected override IReadOnlyList<RowAction<PluginInfo>> Actions =>
        [
            new(
                Enable,
                "dashboard.plugins.enable_plugin",
                MediaPermissionKeys.PluginsManage,
                (key, ct) => Switch(key, plugins.EnablePluginAsync, ct, refuseUnapproved: true),
                plugin => plugin.ApprovalReason is null
            ),
            new(
                Disable,
                "dashboard.plugins.disable_plugin",
                MediaPermissionKeys.PluginsManage,
                (key, ct) => Switch(key, plugins.DisablePluginAsync, ct)
            ),
            new(
                Consent,
                "dashboard.plugins.grant_consent",
                MediaPermissionKeys.PluginsManage,
                async (key, _) => GrantConsent(await writes.Consent(RowKeys.UlidOf(key), [])),
                plugin => plugin.ApprovalReason is null
            ),
        ];

    private static void GrantConsent(PluginConsentOutcome outcome)
    {
        if (outcome == PluginConsentOutcome.NotFound)
            throw new ServerError(ProblemCatalogue.Content.NotFound, "Plugin not found");

        if (outcome == PluginConsentOutcome.AwaitingApproval)
            throw new ServerError(ProblemCatalogue.Request.Invalid, Awaiting);
    }

    private async Task Switch(
        string key,
        Func<Ulid, CancellationToken, Task> turn,
        CancellationToken ct,
        bool refuseUnapproved = false
    )
    {
        Ulid id = RowKeys.UlidOf(key);
        PluginInfo? plugin = plugins.GetInstalledPlugins().FirstOrDefault(info => info.Id == id);
        RowKeys.Found(plugin is not null, "Plugin not found");

        if (refuseUnapproved && plugin!.ApprovalReason is not null)
            throw new ServerError(ProblemCatalogue.Request.Invalid, Awaiting);

        try
        {
            await turn(id, ct);
        }
        catch (InvalidOperationException ex)
        {
            throw new ServerError(ProblemCatalogue.Content.NotFound, ex.Message);
        }
    }

    private static readonly IReadOnlyList<Column<PluginInfo>> Columns =
    [
        new("name", "common.name", ColumnKind.Text, row => row.Name),
        new("version", "common.version", ColumnKind.Text, row => row.Version.ToString()),
        new("status", "common.status", ColumnKind.State, row => row.Status.ToString()),
        new("author", "common.author", ColumnKind.Text, row => row.Author ?? string.Empty),
        new("approval", "dashboard.plugins.waiting_for_approval", ColumnKind.Text, row =>
            row.ApprovalReason ?? string.Empty
        ),
        new("trusted", "common.trusted", ColumnKind.State, row => Raw.Flag(row.Trusted)),
        new("verified", "common.verified", ColumnKind.State, row => Raw.Flag(row.Verified)),
    ];

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<PluginInfo>]
    public Task<NMDataTable?> Plugins([FromBody] TableSort? sort) =>
        ActionTableOf(
            MediaPermissionKeys.PluginsManage,
            () => Task.FromResult<IEnumerable<PluginInfo>>(plugins.GetInstalledPlugins()),
            Columns,
            row => row.Id,
            sort,
            ByName,
            Enable,
            Disable,
            Consent
        );
}
