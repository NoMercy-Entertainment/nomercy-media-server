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

using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NoMercy.Api.DTOs.Dashboard;
using NoMercy.Authorization;
using NoMercy.Pages.Dashboard.Actions;

namespace NoMercy.Api.Controllers.V1.Dashboard.Admin;

/// <summary>
/// Authenticated dashboard surface for configuring intake (drop folder +
/// webhook token). Separate from <c>IntakeWebhookController</c>, which is the
/// anonymous, token-gated machine-to-machine endpoint a render client calls to
/// notify the server of a dropped file.
/// </summary>
[ApiController]
[Tags("Dashboard Intake")]
[ApiVersion(1.0)]
[Authorize(Policy = MediaPermissionKeys.IntakeManage)]
[Route("api/v{version:apiVersion}/dashboard/intake", Order = 10)]
public class IntakeController(IIntakeWrites intake) : BaseController
{
    public const string WebhookPath = "api/v1/intake/webhook";
    public const string WebhookHeader = "X-Intake-Token";

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        IntakeState state = await intake.State(ct);

        return Ok(
            new
            {
                dropFolder = state.DropFolder,
                hasToken = state.HasToken,
                webhookPath = WebhookPath,
                webhookHeader = WebhookHeader,
            }
        );
    }

    [HttpPut]
    [Route("drop-folder")]
    public async Task<IActionResult> SetDropFolder(
        [FromBody] SetDropFolderRequest? request,
        CancellationToken ct
    )
    {
        WriteResult<string?> result = await intake.SetDropFolder(request?.Path, ct);

        return result.IsDone switch
        {
            true => Ok(new { dropFolder = result.Data }),
            false => RefusedResponse(result),
        };
    }

    [HttpPost]
    [Route("token")]
    public async Task<IActionResult> IssueToken(CancellationToken ct) =>
        Ok(new { token = await intake.IssueToken(ct) });
}
