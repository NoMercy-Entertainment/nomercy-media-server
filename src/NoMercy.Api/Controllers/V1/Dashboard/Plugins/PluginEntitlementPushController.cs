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
using Microsoft.Extensions.Logging;
using NoMercy.Authorization;
using NoMercy.PluginSdk.Entitlements;

namespace NoMercy.Api.Controllers.V1.Dashboard.Plugins;

/// <summary>
/// Where nomercy.tv pushes a signed entitlement bundle the moment a purchase
/// or revoke happens. It lands through the same check and store as a pull.
/// </summary>
[ApiController]
[Tags("Dashboard Server Plugins")]
[ApiVersion(1.0)]
[Authorize(Policy = MediaPermissionKeys.PluginsManage)]
[Route("api/v{version:apiVersion}/dashboard/plugins", Order = 10)]
public class PluginEntitlementPushController(
    PluginEntitlementClient client,
    ILogger<PluginEntitlementPushController>? logger = null
) : BaseController
{
    private const int MaximumBodyBytes = 1024 * 1024;

    [HttpPost("entitlements")]
    [RequestSizeLimit(MaximumBodyBytes)]
    public async Task<IActionResult> Receive(CancellationToken ct)
    {
        string body;
        using (StreamReader reader = new(Request.Body))
            body = await reader.ReadToEndAsync(ct);

        try
        {
            if (!client.Accept(body))
                return BadRequestResponse("The entitlement bundle was not accepted.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger?.LogError(
                exception,
                "Plugin entitlements: a verified push could not be stored."
            );

            return Problem("The entitlement bundle could not be stored.", statusCode: 500);
        }

        return NoContent();
    }
}
