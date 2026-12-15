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
using NoMercy.Api.DTOs.Common;
using NoMercy.Api.DTOs.Security;
using NoMercy.Authorization;
using NoMercy.Database.Models.Security;
using NoMercy.Pages.Dashboard.Actions;

namespace NoMercy.Api.Controllers.V1.Dashboard.Admin;

/// <summary>
/// The bans a server owner can see, add and lift, plus the thresholds that
/// produce them. A ban nobody can see or undo is a support ticket waiting to
/// happen, so this ships with the enforcement rather than after it.
/// </summary>
[ApiController]
[Tags("Dashboard Security")]
[ApiVersion(1.0)]
[Authorize]
[Route("api/v{version:apiVersion}/dashboard/security", Order = 10)]
public class SecurityController(ISecurityWrites security) : BaseController
{
    [HttpGet]
    [Route("bans")]
    [Authorize(Policy = MediaPermissionKeys.SecurityManage)]
    public async Task<IActionResult> Bans(CancellationToken ct)
    {
        IReadOnlyList<IpBan> bans = await security.Bans(ct);

        return Ok(
            new StatusResponseDto<List<IpBanDto>>
            {
                Status = "ok",
                Data = [.. bans.Select(IpBanDto.From)],
            }
        );
    }

    [HttpPost]
    [Route("bans")]
    [Authorize(Policy = MediaPermissionKeys.SecurityManage)]
    public async Task<IActionResult> Ban([FromBody] BanRequest request, CancellationToken ct)
    {
        WriteResult<IpBan> result = await security.Ban(
            request.Address,
            request.Reason,
            request.Minutes,
            ct
        );

        return result.IsDone switch
        {
            true => Ok(new StatusResponseDto<IpBanDto> { Status = "ok", Data = IpBanDto.From(result.Data!) }),
            false => RefusedResponse(result),
        };
    }

    [HttpDelete]
    [Route("bans/{address}")]
    [Authorize(Policy = MediaPermissionKeys.SecurityManage)]
    public async Task<IActionResult> Unban(string address, CancellationToken ct)
    {
        WriteResult<string> result = await security.Unban(address, ct);

        return result.IsDone switch
        {
            true => Ok(new StatusResponseDto<object> { Status = "ok", Data = new { address } }),
            false => RefusedResponse(result),
        };
    }

    [HttpGet]
    [Route("blocklist-url")]
    [Authorize(Policy = MediaPermissionKeys.SecurityManage)]
    public async Task<IActionResult> BlocklistUrl(CancellationToken ct)
    {
        string token = await security.BlocklistToken(ct);

        return Ok(
            new StatusResponseDto<object> { Status = "ok", Data = new { url = FeedUrl(token) } }
        );
    }

    [HttpPost]
    [Route("blocklist-url/rotate")]
    [Authorize(Policy = MediaPermissionKeys.SecurityManage)]
    public async Task<IActionResult> RotateBlocklistUrl(CancellationToken ct)
    {
        string token = await security.RotateBlocklistToken(ct);

        return Ok(
            new StatusResponseDto<object> { Status = "ok", Data = new { url = FeedUrl(token) } }
        );
    }

    [HttpGet]
    [Route("settings")]
    [Authorize(Policy = MediaPermissionKeys.SecurityManage)]
    public IActionResult Settings() => Ok(SettingsBody(security.Settings()));

    private static StatusResponseDto<AbuseGuardSettingsDto> SettingsBody(SecuritySettings now) =>
        new()
        {
            Status = "ok",
            Data = new()
            {
                Enabled = now.Enabled,
                MaxScore = now.MaxScore,
                WindowMinutes = now.WindowMinutes,
                BanMinutes = now.BanMinutes,
                MaxBanMinutes = now.MaxBanMinutes,
                Allowlist = now.Allowlist,
            },
        };

    [HttpPatch]
    [Route("settings")]
    [Authorize(Policy = MediaPermissionKeys.SecurityManage)]
    public async Task<IActionResult> UpdateSettings(
        [FromBody] AbuseGuardSettingsRequest request,
        CancellationToken ct
    )
    {
        WriteResult<SecuritySettings> result = await security.UpdateSettings(
            new(
                request.Enabled,
                request.MaxScore,
                request.WindowMinutes,
                request.BanMinutes,
                request.MaxBanMinutes,
                request.Allowlist
            ),
            ct
        );

        return result.IsDone switch
        {
            true => Ok(SettingsBody(result.Data!)),
            false => RefusedResponse(result),
        };
    }

    private string FeedUrl(string token) =>
        $"{Request.Scheme}://{Request.Host}/security/blocklist/{token}";
}
