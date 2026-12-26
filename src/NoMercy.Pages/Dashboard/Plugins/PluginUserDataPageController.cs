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
using NoMercy.Pages.Media;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.PluginPages;

public sealed record UserDataBody(string? PluginId, string? UserId);

/// <summary>
/// Deletes what a plugin holds about one account, for a caller who manages plugins.
/// A person deleting their own data uses the old per-user route.
/// </summary>
[Authorize(Policy = MediaPermissionKeys.PluginsManage)]
[Tags("Dashboard Plugins")]
[Page("pages/dashboard/plugins/user-data", Title = "dashboard.plugins.data_about_me")]
public class PluginUserDataPageController(IPluginManager plugins, IPluginUserDataWrites userData)
    : MediaPage
{
    public const string DeleteId = "delete-user-data";

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public NMContainer Delete() =>
        PluginForms.Form(
            DeleteId,
            "/pages/dashboard/plugins/user-data/delete",
            PluginForms.PluginChoice(
                plugins.GetInstalledPlugins().Select(plugin => (plugin.Id, plugin.Name))
            ),
            PluginForms.TextField("userId", "dashboard.plugins.account_or_own", false)
        );

    [HttpPost("delete")]
    public Task<WriteAnswer> DeleteData([FromBody] UserDataBody body)
    {
        string key = body.UserId switch
        {
            { } given when !string.IsNullOrWhiteSpace(given) => given,
            _ => ClientInfo.Account.Id,
        };
        Guid account = RowKeys.GuidOf(key);
        userData.Delete(User, PluginForms.PluginOf(body.PluginId), account).Ensure();

        return Done("dashboard.plugins.account_data_deleted");
    }
}
