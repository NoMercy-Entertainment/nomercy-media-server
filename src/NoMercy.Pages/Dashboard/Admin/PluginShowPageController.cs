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
using Microsoft.AspNetCore.Mvc;
using Newtonsoft.Json;
using NoMercy.Authorization;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.Problems;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Admin;

/// <summary>Which plugin to show, and how to sort the table.</summary>
public sealed record PluginShowRequest : TableSort
{
    [JsonProperty("id")] public string? Id { get; init; }
}

/// <summary>What the uninstall form sends. The data stays unless the owner says it goes.</summary>
public sealed record PluginUninstallForm
{
    [JsonProperty("id")] public string? Id { get; init; }
    [JsonProperty("keep_data")] public bool KeepData { get; init; } = true;
}

/// <summary>One installed plugin: its facts, the newer versions on offer, what it asks for, and uninstall.</summary>
[Authorize(Policy = MediaPermissionKeys.PluginsManage)]
[Tags("Dashboard Plugin")]
[Page("pages/dashboard/plugins/show", Title = "Plugin")]
public class PluginShowPageController(
    IPluginManager plugins,
    IPluginRepository repository,
    IPluginRequestSource requests
) : DashboardPage
{
    public const string Missing = "Plugin not found";

    private static readonly IReadOnlyList<Column<PluginVersionEntry>> Versions =
    [
        new("version", "Version", ColumnKind.Text, row => row.Version),
    ];

    private static readonly IReadOnlyList<Column<PluginRequestRow>> Asks =
    [
        new("kind", "Kind", ColumnKind.Text, row => row.Kind),
        new("value", "Value", ColumnKind.Text, row => row.Value),
        new("reason", "Reason", ColumnKind.Text, row => row.Reason),
    ];

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    [UpdateOn<PluginInfo>]
    public Task<NMDataTable?> Details([FromBody] PluginShowRequest? request) =>
        FactsOf(MediaPermissionKeys.PluginsManage, () => Task.FromResult(Facts(Installed(request))), request);

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    [UpdateOn<PluginInfo>]
    [UpdateOn<PluginRepositoryInfo>]
    public Task<NMDataTable?> Updates([FromBody] PluginShowRequest? request) =>
        Rows(request, () => NewerVersions(Installed(request)), Versions, row => $"version_{row.Version}", "version");

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn<PluginInfo>]
    [UpdateOn(When.PageLoad)]
    public Task<NMDataTable?> Requests([FromBody] PluginShowRequest? request) =>
        Rows(request, () => requests.For(Installed(request).Id), Asks, row => $"request_{row.Kind}_{row.Value}", "kind");

    private Task<NMDataTable?> Rows<T>(
        PluginShowRequest? request,
        Func<IEnumerable<T>> rows,
        IReadOnlyList<Column<T>> columns,
        Func<T, string> id,
        string sortKey
    ) =>
        TableOf(
            MediaPermissionKeys.PluginsManage,
            () => Task.FromResult(rows()),
            columns,
            id,
            request,
            new() { Key = sortKey }
        );

    [HttpPost("uninstall")]
    public async Task<WriteAnswer> Uninstall([FromBody] PluginUninstallForm form)
    {
        Ulid id = RowKeys.UlidOf(form.Id ?? string.Empty);
        try
        {
            await plugins.UninstallPluginAsync(id, form.KeepData, Aborted);
        }
        catch (InvalidOperationException ex)
        {
            throw new ServerError(ProblemCatalogue.Content.NotFound, ex.Message);
        }

        return await Tell(Change.Of<PluginInfo>(), "Plugin uninstalled successfully");
    }

    private PluginInfo Installed(PluginShowRequest? request)
    {
        Ulid id = RowKeys.UlidOf(request?.Id ?? string.Empty);

        return plugins.GetInstalledPlugins().FirstOrDefault(plugin => plugin.Id == id)
            ?? throw new ServerError(ProblemCatalogue.Content.NotFound, Missing);
    }

    private IEnumerable<PluginVersionEntry> NewerVersions(PluginInfo plugin) =>
        repository
            .GetAvailablePlugins()
            .Where(entry => entry.Id == plugin.Id)
            .SelectMany(entry => entry.Versions)
            .Where(entry => PluginVersionRules.IsNewer(entry.Version, plugin.Version.ToString()));

    private static IEnumerable<FactRow> Facts(PluginInfo plugin) =>
    [
        new("name", "Name", plugin.Name),
        new("description", "Description", plugin.Description),
        new("version", "Version", plugin.Version.ToString()),
        new("status", "Status", plugin.Status.ToString()),
        new("author", "Author", plugin.Author),
        new("license", "License", plugin.License),
        new("project_url", "Project", plugin.ProjectUrl),
        new("approval", "Waiting for approval", plugin.ApprovalReason),
        new("malfunction", "Malfunction", plugin.Malfunction),
        new("trusted", "Trusted", Raw.Flag(plugin.Trusted)),
        new("verified", "Verified", Raw.Flag(plugin.Verified)),
    ];
}
