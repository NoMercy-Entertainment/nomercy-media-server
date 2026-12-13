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
using NoMercy.Authorization;

namespace NoMercy.Service.Authorization;

/// <summary>Succeeds a right's requirement when the caller's role bundle holds that right.</summary>
public class MediaPermissionHandler(
    IMediaAuthorizationPolicy policy,
    ILogger<MediaPermissionHandler> logger
) : AuthorizationHandler<MediaPermissionRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        MediaPermissionRequirement requirement
    )
    {
        // A policy-check throw otherwise surfaces as an unlogged 500; log and
        // leave the requirement unmet (deny) instead.
        try
        {
            if (policy.Holds(context.User, requirement.Key))
                context.Succeed(requirement);
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Authorization check for right {Right} threw — denying",
                requirement.Key
            );
            RightsLog.Write(logger, false, requirement.Key, context.User.UserId());
        }

        return Task.CompletedTask;
    }
}
