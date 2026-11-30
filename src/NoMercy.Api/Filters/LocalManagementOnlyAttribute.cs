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
using Microsoft.AspNetCore.Mvc.Filters;
using NoMercy.Networking.Discovery;

namespace NoMercy.Api.Filters;

/// <summary>Allows only requests from the local management pipe or Unix socket.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public class LocalManagementOnlyAttribute : Attribute, IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        if (context.HttpContext.Features.Get<LocalManagementTransportFeature>() is not null)
            return;

        context.Result = new JsonResult(
            new
            {
                status = "error",
                message = "Management API is only accessible on the local pipe or socket",
            }
        )
        {
            StatusCode = 403,
        };
    }
}
