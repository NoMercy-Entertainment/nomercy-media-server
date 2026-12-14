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

using System.Security.Claims;
using NoMercy.Authorization;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.UserData;

namespace NoMercy.Api.DashboardWrites;

/// <summary>Removes what a plugin holds about one person: a person may always do it for themselves, only the owner for somebody else.</summary>
public class PluginUserDataWrites(
    IPluginManager plugins,
    IMediaAuthorizationPolicy policy,
    PluginUserDataExporter data
) : IPluginUserDataWrites
{
    public PluginWrite Delete(ClaimsPrincipal caller, Ulid pluginId, Guid userId)
    {
        if (Refuse(caller, pluginId, userId) is { } refusal)
            return refusal;

        data.Purge(pluginId, userId);

        return PluginWrite.Done("Everything this plugin held about that account is gone");
    }

    /// <summary>The check the export route shares with the delete.</summary>
    public PluginWrite? Refuse(ClaimsPrincipal caller, Ulid pluginId, Guid userId)
    {
        if (userId != caller.UserId() && !policy.Holds(caller, MediaPermissionKeys.PluginsManage))
            return PluginWrite.Forbidden("That is not your account");

        if (plugins.GetPluginInfo(pluginId) is null)
            return PluginWrite.NotFound("Plugin not found");

        return null;
    }
}
