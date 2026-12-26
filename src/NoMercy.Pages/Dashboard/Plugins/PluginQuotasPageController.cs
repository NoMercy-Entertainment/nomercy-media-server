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

using System.Diagnostics.CodeAnalysis;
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

/// <summary>Marks the change a saved quota makes: the plugin's allowance.</summary>
public sealed record PluginQuotaChange;

public sealed record QuotaBody(
    string? PluginId,
    string? CpuPercent,
    string? MemoryBytes,
    string? DiskBytes,
    string? UploadBytesPerSecond
);

/// <summary>What the owner allows one plugin, in the units of the old route. Zero or less means no limit.</summary>
[Authorize(Policy = MediaPermissionKeys.PluginsManage)]
[Tags("Dashboard Plugins")]
[Page("pages/dashboard/plugins/quotas", Title = "dashboard.plugins.limits")]
public class PluginQuotasPageController(IPluginManager plugins, IPluginQuotaWrites quotas)
    : MediaPage
{
    public const string SetId = "set-quota";

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<PluginInfo>]
    public NMContainer Quota() =>
        PluginForms.Form(
            SetId,
            "/pages/dashboard/plugins/quotas/set",
            PluginForms.PluginChoice(
                plugins.GetInstalledPlugins().Select(plugin => (plugin.Id, plugin.Name))
            ),
            Number("cpuPercent", "dashboard.plugins.processor_limit"),
            Number("memoryBytes", "dashboard.plugins.memory_limit"),
            Number("diskBytes", "dashboard.plugins.disk_limit"),
            Number("uploadBytesPerSecond", "dashboard.plugins.upload_limit")
        );

    private static NMTextField Number(string name, [ConstantExpected] string label) =>
        PluginForms.TextField(name, label, true, FieldTypes.Number);

    [HttpPost("set")]
    public Task<WriteAnswer> Set([FromBody] QuotaBody body)
    {
        PluginQuotaInput input = new(
            PluginForms.NumberOf<double>(body.CpuPercent),
            PluginForms.NumberOf<long>(body.MemoryBytes),
            PluginForms.NumberOf<long>(body.DiskBytes),
            PluginForms.NumberOf<long>(body.UploadBytesPerSecond)
        );
        quotas.Set(PluginForms.PluginOf(body.PluginId), input).Ensure();

        return Changed<PluginQuotaChange>("dashboard.plugins.quota_saved");
    }
}
