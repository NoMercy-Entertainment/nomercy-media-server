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
using NoMercy.NmSystem.Unions;
using NoMercy.Rune.Engine;

namespace NoMercy.Realtime.Devices;

/// <summary>GET /api/v1/devices?for=&lt;kind&gt;: the picker list, from the stored rows plus live presence.</summary>
public static class DevicesEndpoint
{
    public const string Path = "/api/v1/devices";

    public static IEndpointRouteBuilder MapDevices(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet(Path, List).RequireAuthorization();
        endpoints.MapGet(NoticesPath, Notices).RequireAuthorization();
        endpoints.MapPost(TakenPath, Taken).RequireAuthorization();
        endpoints.MapDelete(DevicePath, Forget).RequireAuthorization();
        endpoints.MapPost(WakePath, Wake).RequireAuthorization();
        return endpoints;
    }

    public const string WakePath = DevicePath + "/wake";

    // ?for=music or ?for=video. Another user's device answers as an unknown one.
    private static async Task<IResult> Wake(
        HttpContext http,
        IDeviceWake wake,
        IMediaAuthorizationPolicy policy,
        string deviceId,
        string? @for
    )
    {
        if (Caller(http, policy) is not { } userId)
            return Results.Forbid();

        return await wake.Wake(
            userId,
            deviceId,
            @for ?? string.Empty,
            BearerOf(http.Request)
        ) switch
        {
            DeviceWoken woken => Results.Content(RuneJson.Write(woken), "application/json"),
            NotFound => Results.NotFound(),
            Refused refused => Results.BadRequest(refused.Reason),
        };
    }

    public const string NoticesPath = Path + "/notices";
    public const string TakenPath = NoticesPath + "/taken";
    public const string DevicePath = Path + "/{deviceId}";

    // The notices of the caller only. A plain read: a retry or a prefetch loses nothing.
    private static async Task<IResult> Notices(
        HttpContext http,
        IDeviceLedger ledger,
        IMediaAuthorizationPolicy policy
    ) =>
        Caller(http, policy) switch
        {
            { } userId => Results.Content(
                RuneJson.Write(await ledger.Notices(userId)),
                "application/json"
            ),
            null => Results.Forbid(),
        };

    // Removes only what the client says it showed, and only the caller's own.
    private static async Task<IResult> Taken(
        HttpContext http,
        IDeviceLedger ledger,
        IMediaAuthorizationPolicy policy,
        TakenNotices taken
    )
    {
        if (Caller(http, policy) is not { } userId)
            return Results.Forbid();

        await ledger.Taken(userId, taken.Ids ?? []);
        return Results.NoContent();
    }

    // Another user's device answers as an unknown one: its id is not confirmed.
    private static async Task<IResult> Forget(
        HttpContext http,
        IDeviceLedger ledger,
        DeviceRegistry devices,
        IMediaAuthorizationPolicy policy,
        string deviceId
    )
    {
        if (Caller(http, policy) is not { } userId)
            return Results.Forbid();

        return await ledger.Forget(userId, deviceId) switch
        {
            ForgottenDevice forgotten => Forgotten(devices, forgotten),
            NotFound => Results.NotFound(),
            Refused => Results.Forbid(),
        };
    }

    private static IResult Forgotten(DeviceRegistry devices, ForgottenDevice forgotten)
    {
        devices.Forget(forgotten.DeviceId);
        return Results.NoContent();
    }

    private static Guid? Caller(HttpContext http, IMediaAuthorizationPolicy policy) =>
        (http.User.UserId(), policy.IsAllowed(http.User)) switch
        {
            (Guid userId, true) when userId != Guid.Empty => userId,
            _ => null,
        };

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
