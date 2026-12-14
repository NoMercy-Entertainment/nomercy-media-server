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
using NoMercy.Api.DTOs.Common;
using NoMercy.Pages.Dashboard.Actions;

namespace NoMercy.Api.Controllers.V1.Dashboard.Plugins;

/// <summary>An old plugin route that shares its write with a dashboard page: the write answers, this sends it in the status the route always sent.</summary>
public abstract class PluginWriteController : BaseController
{
    protected IActionResult Answer(PluginWrite write) =>
        write.Status switch
        {
            PluginWriteStatus.Done => Ok(
                new StatusResponseDto<string> { Status = "ok", Message = write.Message }
            ),
            _ => Refusal(write),
        };

    protected IActionResult Refusal(PluginWrite write) =>
        write.Status switch
        {
            PluginWriteStatus.NotFound => NotFoundResponse(write.Message),
            PluginWriteStatus.Conflict => ConflictResponse(write.Message),
            PluginWriteStatus.Forbidden => UnauthorizedResponse(write.Message),
            PluginWriteStatus.Unavailable => ServiceUnavailableResponse(write.Message),
            _ => UnprocessableEntityResponse(write.Message),
        };
}
