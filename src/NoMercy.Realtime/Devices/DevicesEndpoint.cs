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

using System.Net.Http.Headers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using NoMercy.Authorization;
using NoMercy.Rune.Engine;

namespace NoMercy.Realtime.Devices;

/// <summary>GET /api/v1/devices?for=&lt;kind&gt;: the picker list, from the stored rows plus live presence.</summary>
public static class DevicesEndpoint
{
    public const string Path = "/api/v1/devices";

    public static IEndpointRouteBuilder MapDevices(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(Path, List).RequireAuthorization();
        return endpoints;
    }

    /// <summary>Set to "unavailable" when the list holds this server's devices only because the account did not answer.</summary>
    public const string RemoteHeader = "Remote-Devices";

    private static async Task<IResult> List(
        HttpContext http,
        AccountDeviceList devices,
        IMediaAuthorizationPolicy policy,
        string? @for
    )
    {
        Guid userId = http.User.UserId();
        if (userId == Guid.Empty || !policy.IsAllowed(http.User))
            return Results.Forbid();

        AccountDeviceList.Answer answer = await devices.For(userId, BearerOf(http.Request), @for);
        if (answer.RemoteUnavailable)
            http.Response.Headers[RemoteHeader] = "unavailable";

        return Results.Content(RuneJson.Write(answer.Devices), "application/json");
    }

    private static string? BearerOf(HttpRequest request) =>
        true switch
        {
            _ when AuthenticationHeaderValue.TryParse(
                    request.Headers.Authorization,
                    out AuthenticationHeaderValue? header
                ) && header.Scheme.Equals("Bearer", StringComparison.OrdinalIgnoreCase) =>
                header.Parameter,
            _ => null,
        };
}
