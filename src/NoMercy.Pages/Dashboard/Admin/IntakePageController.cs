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
using NoMercy.Rune;

namespace NoMercy.Pages.Dashboard.Admin;

/// <summary>What the drop folder form sends. A blank path clears the folder.</summary>
public sealed record DropFolderForm
{
    [JsonProperty("path")]
    public string? Path { get; init; }
}

/// <summary>Intake settings beside GET /dashboard/intake: the drop folder, the token state and the webhook address.</summary>
[Authorize(Policy = MediaPermissionKeys.IntakeManage)]
[Tags("Dashboard Intake")]
[Page("pages/dashboard/intake", Title = "nav.intake")]
public class IntakePageController(IIntakeWrites intake) : DashboardPage
{
    public const string WebhookPath = "api/v1/intake/webhook";
    public const string WebhookHeader = "X-Intake-Token";
    public const string FolderId = "drop-folder";
    public const string RotateId = "rotate-token";
    public const string TokenIssued = "dashboard.intake.new_token";
    private const string DropFolderLabel = "dashboard.intake.drop_folder";

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<IntakeState>]
    public Task<NMDataTable?> Settings([FromBody] TableSort? sort) =>
        FactsOf(
            MediaPermissionKeys.IntakeManage,
            async () => Facts(await intake.State(Aborted)),
            sort
        );

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad), UpdateOn<IntakeState>]
    public async Task<NMContainer?> FolderForm()
    {
        if (!ClientInfo.Account.Can(MediaPermissionKeys.IntakeManage))
            return null;

        IntakeState state = await intake.State(Aborted);
        return FormFields.Form(
            DropFolderLabel,
            UiActions.Request<IntakePageController>(FolderId, nameof(SetDropFolder)),
            FormFields.Text("path", DropFolderLabel, state.DropFolder ?? string.Empty)
        );
    }

    [Slot]
    [ShowFor(Screen.Phone, Screen.Desktop, Screen.Tv)]
    [UpdateOn(When.PageLoad)]
    public NMContainer? RotateTokenForm() =>
        ClientInfo.Account.Can(MediaPermissionKeys.IntakeManage) switch
        {
            true => FormFields.Form(
                "dashboard.intake.webhook_token",
                UiActions.Request<IntakePageController>(RotateId, nameof(RotateToken))
            ),
            false => null,
        };

    [HttpPost("drop-folder")]
    public async Task<WriteAnswer> SetDropFolder([FromBody] DropFolderForm form)
    {
        WriteResult<string?> result = await intake.SetDropFolder(form.Path, Aborted);
        result.OrThrow();
        return await Tell(Change.Of<IntakeState>(), Words.Verbatim(result.Message));
    }

    [HttpPost("token")]
    public async Task<WriteAnswer> RotateToken() =>
        await Tell(
            Change.Of<IntakeState>(),
            new Text(TokenIssued, new { token = await intake.IssueToken(Aborted) })
        );

    private static IEnumerable<FactRow> Facts(IntakeState state) =>
        [
            new("drop_folder", DropFolderLabel, state.DropFolder ?? string.Empty),
            new("has_token", "dashboard.intake.webhook_token_issued", Raw.Flag(state.HasToken)),
            new("webhook_path", "dashboard.intake.webhook_path", WebhookPath),
            new("webhook_header", "dashboard.intake.webhook_header", WebhookHeader),
        ];
}
