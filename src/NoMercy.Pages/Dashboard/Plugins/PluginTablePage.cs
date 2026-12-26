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
using Microsoft.Extensions.DependencyInjection;
using NoMercy.Authorization;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.PluginPages;

/// <summary>A plugin dashboard table with row actions. Only a caller who manages plugins reaches it.</summary>
[Authorize(Policy = MediaPermissionKeys.PluginsManage)]
[Tags("Dashboard Plugins")]
public abstract class PluginTablePage<TRow, TSelf> : ActionTablePage<TRow, TSelf>
    where TSelf : PluginTablePage<TRow, TSelf>
{
    protected static readonly TableSort ByName = new() { Key = "name", Descending = false };

    /// <summary>A row action every plugin table has the same right for.</summary>
    protected static RowAction<TRow> Manage(
        string key,
        Text label,
        Func<string, CancellationToken, Task> run,
        Func<TRow, bool>? applies = null
    ) => new(key, label, MediaPermissionKeys.PluginsManage, run, applies);

    /// <summary>Tells every client the table's data changed, with a message that holds a value only known now.</summary>
    protected async Task<WriteAnswer> Published(Text message)
    {
        await HttpContext
            .RequestServices.GetRequiredService<IChangePublisher>()
            .ToEveryone(ActionChange);

        return new() { Message = message, Change = ActionChange };
    }

    /// <summary>The write finished, or it answers its refusal as the problem a page gives.</summary>
    protected static async Task Ensured(Task<PluginWrite> write) => (await write).Ensure();
}
