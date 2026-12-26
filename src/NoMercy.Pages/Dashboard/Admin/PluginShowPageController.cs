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
using Newtonsoft.Json;
using NoMercy.Authorization;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Forms;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Pages.Texts;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.Problems;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Admin;

/// <summary>What the uninstall form sends. The data stays unless the owner says it goes.</summary>
public sealed record PluginUninstallForm
{
    [JsonProperty("id")]
    public string? Id { get; init; }

    [JsonProperty("keep_data")]
    public bool KeepData { get; init; } = true;
}

/// <summary>What the plugin holds, or asks for and has not been given.</summary>
public sealed record GrantRow(string Kind, string Value, string Reason, bool Held);

/// <summary>What a control form sends: the plugin, and for an update the version.</summary>
public sealed record PluginControlForm
{
    [JsonProperty("id")]
    public string? Id { get; init; }

    [JsonProperty("version")]
    public string? Version { get; init; }
}

/// <summary>One installed plugin: its facts, the newer versions on offer, what it asks for, and uninstall.</summary>
[Authorize(Policy = MediaPermissionKeys.PluginsManage)]
[Tags("Dashboard Plugin")]
[Page("pages/dashboard/plugins/manage/{id}", Title = "common.plugin")]
public class PluginShowPageController(
    IPluginManager plugins,
    IPluginRepository repository,
    IPluginRequestSource requests,
    IPluginGrantWrites grants,
    IPluginWrites consent,
    IPluginInstallWrites installs
) : ActionTablePage<GrantRow, PluginShowPageController>
{
    public const string Missing = "Plugin not found";
    public const string Revoke = "revoke";
    public const string Allow = "allow";
    public const string Deny = "deny";
    public const string ControlId = "plugin-control";
    private const string AwaitingText =
        "This plugin is waiting for your approval. Approve it first; nothing else turns it on";

    protected override string RowPrefix => "grant_";

    protected override Change ActionChange => Change.Of<PluginInfo>();

    // A row id is plugin|kind|value, because the action request carries no page route.
    protected override IReadOnlyList<RowAction<GrantRow>> Actions =>
        [
            new(
                Revoke,
                "common.revoke",
                MediaPermissionKeys.PluginsManage,
                async (key, ct) =>
                {
                    (Ulid id, string kind, string value) = GrantKey(key);
                    (await grants.Revoke(id, kind, value, ct)).Ensure();
                },
                row => row.Held
            ),
            new(
                Allow,
                "dashboard.plugins.grant",
                MediaPermissionKeys.PluginsManage,
                (key, _) => Resolve(key, granted: true),
                row => !row.Held
            ),
            new(
                Deny,
                "dashboard.plugins.deny",
                MediaPermissionKeys.PluginsManage,
                (key, _) => Resolve(key, granted: false),
                row => !row.Held
            ),
        ];

    private Task Resolve(string key, bool granted)
    {
        (Ulid id, string kind, string value) = GrantKey(key);
        grants.Resolve(id, kind, value, granted).Ensure();
        return Task.CompletedTask;
    }

    private static (Ulid Id, string Kind, string Value) GrantKey(string key)
    {
        string[] parts = key.Split('|', 3);
        if (parts.Length != 3)
            throw new ServerError(ProblemCatalogue.Request.Invalid, RowKeys.UnknownRow);

        return (RowKeys.UlidOf(parts[0]), parts[1], parts[2]);
    }

    private static readonly IReadOnlyList<Column<PluginVersionEntry>> Versions =
    [
        new("version", "common.version", ColumnKind.Text, row => row.Version),
    ];

    private static IReadOnlyList<Column<GrantRow>> Asks(ViewerTexts texts) =>
        [
            new("kind", "common.kind", ColumnKind.Text, row => row.Kind),
            new("value", "common.value", ColumnKind.Text, row => row.Value),
            new("reason", "common.reason", ColumnKind.Text, row => row.Reason),
            new("state", "common.state", ColumnKind.Text, row =>
                row.Held switch
                {
                    true => texts.Of("dashboard.plugins.granted"),
                    false => texts.Of("dashboard.plugins.asked_for"),
                }
            ),
        ];

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    [UpdateOn<PluginInfo>]
    public Task<NMDataTable?> Details(string id, [FromBody] TableSort? sort) =>
        FactsOf(
            MediaPermissionKeys.PluginsManage,
            () => Task.FromResult(Facts(Installed(id))),
            sort
        );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    [UpdateOn<PluginInfo>]
    [UpdateOn<PluginRepositoryInfo>]
    public Task<NMDataTable?> Updates(string id, [FromBody] TableSort? sort) =>
        Rows(
            sort,
            () => NewerVersions(Installed(id)),
            Versions,
            row => $"version_{row.Version}",
            "version"
        );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn<PluginInfo>]
    [UpdateOn(When.PageLoad)]
    public Task<NMDataTable?> Grants(string id, [FromBody] TableSort? sort)
    {
        RouteIds = [id];

        return ActionTableOf(
            MediaPermissionKeys.PluginsManage,
            () => Task.FromResult(GrantRows(Installed(id).Id)),
            Asks(Texts),
            row => $"{id}|{row.Kind}|{row.Value}",
            sort,
            new() { Key = "kind" },
            Revoke,
            Allow,
            Deny
        );
    }

    private IEnumerable<GrantRow> GrantRows(Ulid pluginId) =>
        grants
            .Held(pluginId)
            .Select(grant => new GrantRow(grant.Kind, grant.Value, grant.Reason, Held: true))
            .Concat(
                requests
                    .For(pluginId)
                    .Select(ask => new GrantRow(ask.Kind, ask.Value, ask.Reason, Held: false))
            );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<PluginInfo>]
    public Task<NMDataTable?> Mounts(string id, [FromBody] TableSort? sort) =>
        Rows(
            sort,
            () => OwnerMounts(Installed(id)),
            Screens(Installed(id).Id),
            row => $"mount_{row.Route}",
            "label"
        );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public NMContainer? Controls(string id)
    {
        if (!ClientInfo.Account.Can(MediaPermissionKeys.PluginsManage))
            return null;

        return FormFields.Group(
            ControlForm("common.enable", nameof(Enable), id),
            ControlForm("common.disable", nameof(Disable), id),
            ControlForm("common.restart", nameof(Restart), id),
            ControlForm("dashboard.plugins.approve", nameof(Approve), id),
            ControlForm("dashboard.plugins.give_consent", nameof(Consent), id),
            ControlForm("dashboard.plugins.withdraw_consent", nameof(WithdrawConsent), id),
            ControlForm(
                "common.update",
                nameof(Update),
                id,
                FormFields.Text("version", "dashboard.plugins.version_or_newest")
            )
        );
    }

    private static NMContainer ControlForm(
        Text title,
        string method,
        string id,
        params IComponent[] more
    ) =>
        FormFields.Form(
            title,
            UiActions.Request<PluginShowPageController>(
                $"{ControlId}-{method.ToLowerInvariant()}",
                method,
                null,
                id
            ),
            [
                FormFields.Text("id", "dashboard.plugins.plugin_id", id),
                .. more,
            ]
        );

    private static IEnumerable<PluginUiMount> OwnerMounts(PluginInfo plugin) =>
        (plugin.Capabilities?.Ui?.Mounts ?? []).Where(mount =>
            !FrontendSections.Contains(SectionOf(mount))
        );

    private static string SectionOf(PluginUiMount mount) =>
        PluginUiSection.OrFallback(mount.Section);

    // The prefix every client registers for this section; no client routes a path without it.
    private static string LinkOf(Ulid pluginId, PluginUiMount mount) =>
        $"{PluginRoutes.PrefixFor(SectionOf(mount), pluginId).TrimEnd('/')}/{mount.Route.TrimStart('/')}";

    private static IReadOnlyList<Column<PluginUiMount>> Screens(Ulid pluginId) =>
        [
            new("label", "dashboard.plugins.screen", ColumnKind.Text, row => row.Label),
            new("section", "dashboard.plugins.section", ColumnKind.Text, row => row.Section),
            new("link", "dashboard.plugins.link", ColumnKind.Text, row => LinkOf(pluginId, row)),
        ];

    private static readonly IReadOnlySet<string> FrontendSections = new HashSet<string>(
        [PluginUiSection.Music, PluginUiSection.Video, PluginUiSection.Library],
        StringComparer.OrdinalIgnoreCase
    );

    private Task<NMDataTable?> Rows<T>(
        TableSort? sort,
        Func<IEnumerable<T>> rows,
        IReadOnlyList<Column<T>> columns,
        Func<T, string> rowId,
        string sortKey
    ) =>
        TableOf(
            MediaPermissionKeys.PluginsManage,
            () => Task.FromResult(rows()),
            columns,
            rowId,
            sort,
            new() { Key = sortKey }
        );

    [HttpPost("enable")]
    public Task<WriteAnswer> Enable([FromBody] PluginControlForm form) =>
        Control(form, "dashboard.plugins.enabled", (id, ct) =>
            Approved(id, plugins.EnablePluginAsync, ct)
        );

    [HttpPost("disable")]
    public Task<WriteAnswer> Disable([FromBody] PluginControlForm form) =>
        Control(form, "dashboard.plugins.disabled", (id, ct) => plugins.DisablePluginAsync(id, ct));

    [HttpPost("restart")]
    public Task<WriteAnswer> Restart([FromBody] PluginControlForm form) =>
        Control(form, "dashboard.plugins.restarted", (id, ct) =>
            Approved(id, plugins.RestartPluginAsync, ct)
        );

    [HttpPost("approve")]
    public Task<WriteAnswer> Approve([FromBody] PluginControlForm form) =>
        Control(form, "dashboard.plugins.approved", (id, ct) =>
            IsAwaiting(id) switch
            {
                true => plugins.ApprovePluginAsync(id, ct),
                false => throw new ServerError(
                    ProblemCatalogue.Request.Invalid,
                    "This plugin is not waiting for approval"
                ),
            }
        );

    [HttpPost("consent")]
    public Task<WriteAnswer> Consent([FromBody] PluginControlForm form) =>
        Control(form, "dashboard.plugins.consent_granted", async (id, _) =>
        {
            PluginConsentOutcome outcome = await consent.Consent(id, []);
            if (outcome == PluginConsentOutcome.NotFound)
                throw new ServerError(ProblemCatalogue.Content.NotFound, Missing);
            if (outcome == PluginConsentOutcome.AwaitingApproval)
                throw new ServerError(ProblemCatalogue.Request.Invalid, AwaitingText);
        });

    [HttpPost("withdraw-consent")]
    public Task<WriteAnswer> WithdrawConsent([FromBody] PluginControlForm form) =>
        Control(form, "dashboard.plugins.consent_withdrawn", async (id, _) =>
            (await grants.RevokeConsent(id)).Ensure()
        );

    [HttpPost("update")]
    public Task<WriteAnswer> Update([FromBody] PluginControlForm form) =>
        Control(form, "dashboard.plugins.updated", async (id, ct) =>
            (await installs.Install(id, VersionOf(form), ct)).Ensure()
        );

    private static string? VersionOf(PluginControlForm form) =>
        string.IsNullOrWhiteSpace(form.Version) switch
        {
            true => null,
            false => form.Version,
        };

    private async Task<WriteAnswer> Control(
        PluginControlForm form,
        Text message,
        Func<Ulid, CancellationToken, Task> run
    )
    {
        Installed(form.Id ?? string.Empty);
        await Guarded(RowKeys.UlidOf(form.Id ?? string.Empty), run);

        return await Tell(Change.Of<PluginInfo>(), message);
    }

    private async Task Guarded(Ulid id, Func<Ulid, CancellationToken, Task> run)
    {
        try
        {
            await run(id, Aborted);
        }
        catch (InvalidOperationException ex)
        {
            throw new ServerError(ProblemCatalogue.Content.NotFound, ex.Message);
        }
    }

    private Task Approved(Ulid id, Func<Ulid, CancellationToken, Task> run, CancellationToken ct) =>
        IsAwaiting(id) switch
        {
            true => throw new ServerError(ProblemCatalogue.Request.Invalid, AwaitingText),
            false => run(id, ct),
        };

    private bool IsAwaiting(Ulid id) =>
        plugins
            .GetInstalledPlugins()
            .Any(plugin => plugin.Id == id && plugin.ApprovalReason is not null);

    [HttpPost("uninstall")]
    public async Task<WriteAnswer> Uninstall([FromBody] PluginUninstallForm form)
    {
        await Guarded(RowKeys.UlidOf(form.Id ?? string.Empty), (id, ct) =>
            plugins.UninstallPluginAsync(id, form.KeepData, ct)
        );

        return await Tell(Change.Of<PluginInfo>(), "dashboard.plugins.uninstalled");
    }

    private PluginInfo Installed(string id)
    {
        Ulid key = RowKeys.UlidOf(id);

        return plugins.GetInstalledPlugins().FirstOrDefault(plugin => plugin.Id == key)
            ?? throw new ServerError(ProblemCatalogue.Content.NotFound, Missing);
    }

    private IEnumerable<PluginVersionEntry> NewerVersions(PluginInfo plugin) =>
        repository
            .GetAvailablePlugins()
            .Where(entry => entry.Id == plugin.Id)
            .SelectMany(entry => entry.Versions)
            .Where(entry => PluginVersionRules.IsNewer(entry.Version, plugin.VersionLabel));

    private static IEnumerable<FactRow> Facts(PluginInfo plugin) =>
        [
            new("name", "common.name", plugin.Name),
            new("description", "common.description", plugin.Description),
            new("version", "common.version", plugin.VersionLabel),
            new("status", "common.status", plugin.Status.ToString()),
            new("author", "common.author", plugin.Author),
            new("license", "dashboard.plugins.license", plugin.License),
            new("project_url", "dashboard.plugins.project", plugin.ProjectUrl),
            new("approval", "dashboard.plugins.waiting_for_approval", plugin.ApprovalReason),
            new("malfunction", "dashboard.plugins.malfunction", plugin.Malfunction),
            new("trusted", "common.trusted", Raw.Flag(plugin.Trusted)),
            new("verified", "common.verified", Raw.Flag(plugin.Verified)),
        ];
}
