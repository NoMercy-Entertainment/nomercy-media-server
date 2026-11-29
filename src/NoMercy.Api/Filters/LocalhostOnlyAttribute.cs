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

using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Net.Http.Headers;

namespace NoMercy.Api.Filters;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public class LocalhostOnlyAttribute : Attribute, IAuthorizationFilter
{
    private static readonly string[] ForwardingHeaders =
    [
        "X-Forwarded-For",
        "X-Real-IP",
        "CF-Connecting-IP",
        "Forwarded",
        "Via",
    ];

    public void OnAuthorization(AuthorizationFilterContext context)
    {
        IPAddress? remoteIp = context.HttpContext.Connection.RemoteIpAddress;

        // No remote IP: named pipe, Unix socket or in-process host. TCP listeners are
        // not all loopback-only, so every TCP request is checked here.
        if (remoteIp is null)
            return;

        if (!IPAddress.IsLoopback(remoteIp) || !IsDirectLocalRequest(context.HttpContext.Request))
        {
            context.Result = new JsonResult(
                new
                {
                    status = "error",
                    message = "Management API is only accessible from localhost",
                }
            )
            {
                StatusCode = 403,
            };
        }
    }

    // Any forwarding header counts, whichever proxies are trusted: a direct caller sends none.
    private static bool IsDirectLocalRequest(HttpRequest request) =>
        !request.Headers.ContainsKey(HeaderNames.Origin)
        && !ForwardingHeaders.Any(request.Headers.ContainsKey)
        && IsLoopbackHost(request.Host.Host);

    private static bool IsLoopbackHost(string host) =>
        host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
        || (IPAddress.TryParse(host, out IPAddress? address) && IPAddress.IsLoopback(address));
}
