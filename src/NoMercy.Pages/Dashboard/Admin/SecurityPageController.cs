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
using NoMercy.Database.Models.Security;
using NoMercy.Kit.Own;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.Pages.Dashboard.Forms;
using NoMercy.Pages.Dashboard.Tables;
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Admin;

/// <summary>What the ban form sends.</summary>
public sealed record BanForm
{
    [JsonProperty("address")]
    public string? Address { get; init; }

    [JsonProperty("minutes")]
    public int Minutes { get; init; }

    [JsonProperty("reason")]
    public string? Reason { get; init; }
}

/// <summary>What the thresholds form sends. A missing value keeps the stored one.</summary>
public sealed record SecuritySettingsForm
{
    [JsonProperty("enabled")]
    public bool? Enabled { get; init; }

    [JsonProperty("max_score")]
    public int? MaxScore { get; init; }

    [JsonProperty("window_minutes")]
    public int? WindowMinutes { get; init; }

    [JsonProperty("ban_minutes")]
    public int? BanMinutes { get; init; }

    [JsonProperty("max_ban_minutes")]
    public int? MaxBanMinutes { get; init; }

    [JsonProperty("allowlist")]
    public string? Allowlist { get; init; }

    public SecuritySettingsChange ToChange() =>
        new(Enabled, MaxScore, WindowMinutes, BanMinutes, MaxBanMinutes, Allowlist);
}

/// <summary>Bans and abuse thresholds beside GET /dashboard/security/bans and /settings. Only a caller who manages security sees or changes them.</summary>
[Authorize(Policy = MediaPermissionKeys.SecurityManage)]
[Tags("Dashboard Security")]
[Page("pages/dashboard/security", Title = "dashboard.security.title")]
public class SecurityPageController(ISecurityWrites security, DashboardTableSettings settings)
    : ActionTablePage<IpBan, SecurityPageController>
{
    public const string BanId = "ban-address";
    public const string SettingsId = "security-settings";
    public const string RotateId = "rotate-blocklist";
    public const string FeedPath = "/security/blocklist/";
    private const string AddressLabel = "common.address";
    private const string ReasonLabel = "common.reason";

    private static readonly TableView<IpBan> View = new(
        MediaPermissionKeys.SecurityManage,
        [
            new("address", AddressLabel, ColumnKind.Text, row => row.Address),
            new("reason", ReasonLabel, ColumnKind.Text, row => row.Reason),
            new("offence_count", "dashboard.security.offences", ColumnKind.Number, row =>
                Raw.Number(row.OffenceCount)
            ),
            new("manual", "dashboard.security.manual", ColumnKind.State, row =>
                Raw.Flag(row.Manual)
            ),
            new("banned_at", "dashboard.security.banned", ColumnKind.Time, row =>
                Raw.Time(row.BannedAt)
            ),
            new("expires_at", "dashboard.security.expires", ColumnKind.Time, row =>
                Raw.Time(row.ExpiresAt)
            ),
        ],
        row => row.Address,
        new() { Key = "banned_at", Descending = true },
        "unban"
    );

    protected override string RowPrefix => "ban_";

    protected override Change ActionChange => Change.Of<IpBan>();

    protected override IReadOnlyList<RowAction<IpBan>> Actions =>
        [
            new(
                "unban",
                "dashboard.security.lift_ban",
                MediaPermissionKeys.SecurityManage,
                async (key, ct) => (await security.Unban(key, ct)).OrThrow()
            ),
        ];

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<IpBan>]
    public Task<NMDataTable?> Bans([FromBody] TableSort? sort) =>
        ActionTableOf(
            View,
            async () => (await security.Bans(Aborted)).Take(settings.RowLimit),
            sort
        );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<SecuritySettings>]
    public Task<NMDataTable?> Thresholds([FromBody] TableSort? sort) =>
        FactsOf(
            MediaPermissionKeys.SecurityManage,
            () => Task.FromResult(Facts(security.Settings())),
            sort
        );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<SecuritySettings>]
    public NMContainer? Forms() =>
        ClientInfo.Account.Can(MediaPermissionKeys.SecurityManage) switch
        {
            true => FormFields.Group(
                BanFormOf(),
                SettingsFormOf(security.Settings()),
                RotateFormOf()
            ),
            false => null,
        };

    [HttpPost("bans")]
    public async Task<WriteAnswer> Ban([FromBody] BanForm form)
    {
        WriteResult<IpBan> result = await security.Ban(
            FormFields.Required(form.Address, "address"),
            form.Reason,
            form.Minutes,
            Aborted
        );
        result.OrThrow();
        return await Changed(Words.Verbatim(result.Message));
    }

    [HttpPatch("settings")]
    public async Task<WriteAnswer> UpdateSettings([FromBody] SecuritySettingsForm form)
    {
        WriteResult<SecuritySettings> result = await security.UpdateSettings(
            form.ToChange(),
            Aborted
        );
        result.OrThrow();
        return await Tell(Change.Of<SecuritySettings>(), Words.Verbatim(result.Message));
    }

    [HttpPost("blocklist-url/rotate")]
    public async Task<WriteAnswer> RotateBlocklistUrl()
    {
        string token = await security.RotateBlocklistToken(Aborted);
        return await Tell(Change.Of<SecuritySettings>(), Words.Verbatim(FeedUrl(token)));
    }

    private string FeedUrl(string token) =>
        $"{HttpContext.Request.Scheme}://{HttpContext.Request.Host}{FeedPath}{token}";

    private static NMContainer BanFormOf() =>
        FormFields.Form(
            "dashboard.security.ban_address",
            UiActions.Request<SecurityPageController>(BanId, nameof(Ban)),
            FormFields.Text("address", AddressLabel),
            FormFields.Number("minutes", "dashboard.security.minutes", SecurityDefaults.BanMinutes),
            FormFields.Text("reason", ReasonLabel)
        );

    private static NMContainer SettingsFormOf(SecuritySettings now) =>
        FormFields.Form(
            "dashboard.security.thresholds",
            UiActions.Request<SecurityPageController>(SettingsId, nameof(UpdateSettings)),
            FormFields.Toggle("enabled", "dashboard.security.guard_enabled", now.Enabled),
            FormFields.Number("max_score", "dashboard.security.offence_threshold", now.MaxScore),
            FormFields.Number(
                "window_minutes",
                "dashboard.security.window_minutes",
                now.WindowMinutes
            ),
            FormFields.Number("ban_minutes", "dashboard.security.ban_minutes", now.BanMinutes),
            FormFields.Number(
                "max_ban_minutes",
                "dashboard.security.longest_ban_minutes",
                now.MaxBanMinutes
            ),
            FormFields.Text("allowlist", "dashboard.security.allowlist", now.Allowlist)
        );

    private static NMContainer RotateFormOf() =>
        FormFields.Form(
            "dashboard.security.blocklist_address",
            UiActions.Request<SecurityPageController>(RotateId, nameof(RotateBlocklistUrl))
        );

    private static IEnumerable<FactRow> Facts(SecuritySettings now) =>
        [
            new("enabled", "dashboard.security.guard_enabled", Raw.Flag(now.Enabled)),
            new("max_score", "dashboard.security.offence_threshold", Raw.Number(now.MaxScore)),
            new(
                "window_minutes",
                "dashboard.security.window_minutes",
                Raw.Number(now.WindowMinutes)
            ),
            new("ban_minutes", "dashboard.security.ban_minutes", Raw.Number(now.BanMinutes)),
            new(
                "max_ban_minutes",
                "dashboard.security.longest_ban_minutes",
                Raw.Number(now.MaxBanMinutes)
            ),
            new("allowlist", "dashboard.security.allowlist", now.Allowlist),
        ];
}

/// <summary>The ban length the ban form starts with.</summary>
public static class SecurityDefaults
{
    public const int BanMinutes = 60;
}
