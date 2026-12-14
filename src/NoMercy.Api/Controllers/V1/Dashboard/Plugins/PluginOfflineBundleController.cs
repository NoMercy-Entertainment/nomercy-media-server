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
using NoMercy.Api.DTOs.Dashboard;
using NoMercy.Authorization;
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Offline;

namespace NoMercy.Api.Controllers.V1.Dashboard.Plugins;

/// <summary>
/// For a server that will never reach NoMercy: the owner turns offline mode
/// on, then carries a signed bundle in from a device that is online.
/// </summary>
[ApiController]
[Tags("Dashboard Server Plugins")]
[ApiVersion(1.0)]
[Authorize(Policy = MediaPermissionKeys.PluginsManage)]
[Route("api/v{version:apiVersion}/dashboard/plugins", Order = 10)]
public class PluginOfflineBundleController(
    PluginOfflineBundleImporter importer,
    IPluginOfflineWrites offlineWrites
) : PluginWriteController
{
    [HttpGet("offline-mode")]
    public IActionResult Index()
    {
        (bool enabled, int days) = offlineWrites.Mode();

        return Ok(
            new DataResponseDto<PluginOfflineModeDto>
            {
                Data = new() { Enabled = enabled, BundleValidityDays = days },
            }
        );
    }

    [HttpPost("offline-mode")]
    public IActionResult Store([FromBody] PluginOfflineModeDto request)
    {
        PluginWrite write = offlineWrites.SetMode(request.Enabled, request.BundleValidityDays);

        return write.IsDone switch
        {
            true => Ok(new DataResponseDto<PluginOfflineModeDto> { Data = request }),
            false => Refusal(write),
        };
    }

    [HttpPost("offline-bundle")]
    public async Task<IActionResult> Import(IFormFile file, CancellationToken ct)
    {
        if (file.Length == 0)
            return UnprocessableEntityResponse("The file is empty.");

        await using Stream stream = file.OpenReadStream();
        PluginRefusal? refusal = importer.Import(stream);

        // The refusal itself, not a sentence about it: the owner reads the
        // same three lines the server logs, and a client can render the fix
        // without knowing what went wrong.
        if (refusal is not null)
            return UnprocessableEntity(new DataResponseDto<PluginRefusal> { Data = refusal });

        await Task.CompletedTask;

        return Ok(new StatusResponseDto<string> { Status = "ok" });
    }
}
