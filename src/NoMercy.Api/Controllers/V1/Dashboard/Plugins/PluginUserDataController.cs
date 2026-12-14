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
using NoMercy.Pages.Dashboard.Actions;
using NoMercy.PluginSdk.UserData;

namespace NoMercy.Api.Controllers.V1.Dashboard.Plugins;

/// <summary>
/// What a plugin holds about one person, handed over or removed.
/// <para>
/// A person may always ask about themselves. Only the owner may ask about
/// somebody else, because on a shared server that is the one account with a
/// reason to: removing what a member left behind after they have gone.
/// </para>
/// </summary>
[ApiController]
[Tags("Dashboard Server Plugins")]
[ApiVersion(1.0)]
[Authorize]
[Route("api/v{version:apiVersion}/dashboard/plugins/{id:ulid}/users/{userId:guid}", Order = 10)]
public class PluginUserDataController(
    IPluginUserDataWrites userDataWrites,
    PluginUserDataExporter data
) : PluginWriteController
{
    [HttpGet("export")]
    public async Task<IActionResult> Export(Ulid id, Guid userId, CancellationToken ct)
    {
        if (userDataWrites.Refuse(User, id, userId) is { } refused)
            return Refusal(refused);

        return Content(await data.ExportAsync(id, userId, ct), "application/json");
    }

    [HttpDelete]
    public IActionResult Destroy(Ulid id, Guid userId) =>
        Answer(userDataWrites.Delete(User, id, userId));
}
