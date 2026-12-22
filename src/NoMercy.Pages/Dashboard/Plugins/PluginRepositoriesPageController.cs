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
using NoMercy.Kit;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Forms;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.PluginPages;

public sealed record RepositoryBody(string? Name, string? Url);

public sealed record OfflineModeBody(bool? Enabled, string? Days);

/// <summary>The repositories this server pulls plugins from, and the offline mode that goes with them.</summary>
[Page("pages/dashboard/plugins/repositories", Title = "Plugin repositories")]
public class PluginRepositoriesPageController(
    IPluginRepository repository,
    IPluginRepositoryWrites writes,
    IPluginOfflineWrites offline
) : PluginTablePage<PluginRepositoryInfo, PluginRepositoriesPageController>
{
    public const string Remove = "remove";
    public const string Trust = "trust";
    public const string Untrust = "untrust";
    public const string AddId = "add-repository";
    public const string RefreshId = "refresh-repositories";
    public const string OfflineId = "offline-mode";

    protected override string RowPrefix => "repository_";

    protected override Change ActionChange => Change.Of<PluginRepositoryInfo>();

    protected override IReadOnlyList<RowAction<PluginRepositoryInfo>> Actions =>
        [
            Manage(Remove, "Remove repository", (key, ct) => Ensured(writes.Remove(key, ct))),
            Manage(
                Trust,
                "Trust repository",
                (key, ct) => Ensured(writes.SetTrust(key, true, ct)),
                repo => !repo.Trusted
            ),
            Manage(
                Untrust,
                "Stop trusting",
                (key, ct) => Ensured(writes.SetTrust(key, false, ct)),
                repo => repo.Trusted
            ),
        ];

    private static readonly IReadOnlyList<Column<PluginRepositoryInfo>> Columns =
    [
        new("name", "Name", ColumnKind.Text, row => row.Name),
        new("url", "Address", ColumnKind.Text, row => row.Url),
        new("enabled", "Enabled", ColumnKind.State, row => Raw.Flag(row.Enabled)),
        new("trusted", "Trusted", ColumnKind.State, row => Raw.Flag(row.Trusted)),
    ];

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<PluginRepositoryInfo>]
    public Task<NMDataTable?> Repositories([FromBody] TableSort? sort) =>
        ActionTableOf(
            MediaPermissionKeys.PluginsManage,
            () => Task.FromResult<IEnumerable<PluginRepositoryInfo>>(repository.GetRepositories()),
            Columns,
            row => row.Name,
            sort,
            ByName,
            Remove,
            Trust,
            Untrust
        );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    public NMContainer NewRepository() =>
        PluginForms.Form(
            AddId,
            "/pages/dashboard/plugins/repositories/add",
            PluginForms.TextField("name", "Repository name", true),
            PluginForms.TextField("url", "Repository address", true, FieldTypes.Url)
        );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    public NMButton Refresh() =>
        PluginForms.Button(
            "Refresh repositories",
            RefreshId,
            "/pages/dashboard/plugins/repositories/refresh"
        );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public NMContainer OfflineMode()
    {
        (bool enabled, int days) = offline.Mode();

        return PluginForms.Form(
            OfflineId,
            "/pages/dashboard/plugins/repositories/offline-mode",
            new NMToggleField()
                .WithLabel(FormFields.Label("Offline mode"))
                .AsField("enabled", enabled),
            PluginForms
                .TextField("days", "Days a bundle is good for", true, FieldTypes.Number)
                .WithValue(days.ToString(System.Globalization.CultureInfo.InvariantCulture))
        );
    }

    [HttpPost("add")]
    public async Task<WriteAnswer> Add([FromBody] RepositoryBody body, CancellationToken ct)
    {
        (
            await writes.Add(PluginForms.Needed(body.Name), PluginForms.Needed(body.Url), ct)
        ).Ensure();

        return await Changed<PluginRepositoryInfo>("Repository added");
    }

    [HttpPost("refresh")]
    public async Task<WriteAnswer> RefreshAll(CancellationToken ct)
    {
        (await writes.Refresh(ct)).Ensure();

        return await Changed<PluginRepositoryInfo>("Repositories refreshed");
    }

    [HttpPost("offline-mode")]
    public Task<WriteAnswer> SetOfflineMode([FromBody] OfflineModeBody body)
    {
        bool enabled = body.Enabled ?? throw RowKeys.NoValue();
        offline.SetMode(enabled, RowKeys.IntValueOf(body.Days)).Ensure();

        return Done("Offline mode saved");
    }
}
