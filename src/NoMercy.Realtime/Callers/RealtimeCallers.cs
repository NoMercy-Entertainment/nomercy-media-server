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

using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using NoMercy.Authorization;
using NoMercy.Realtime.Guests;

namespace NoMercy.Realtime.Callers;

internal sealed class RealtimeCallers(IMediaAuthorizationPolicy policy, IGuestGrants guests)
    : IRealtimeCallers
{
    // The apps already name their device with client_id when they open a hub.
    private const string DeviceQuery = "client_id";
    private const string CountryHeader = "country";

    public RealtimeCaller? Of(HubCallerContext context)
    {
        ClaimsPrincipal? user = context.User;

        if (user is null)
            return null;

        Guid userId = user.UserId();

        if (userId == Guid.Empty)
            return null;

        // A member is never downgraded to a guest; only a refused account is asked for a grant.
        return policy.IsAllowed(user) switch
        {
            true => MemberOf(context, user, userId),
            false => guests.GuestOf(user),
        };
    }

    private RealtimeCaller MemberOf(HubCallerContext context, ClaimsPrincipal user, Guid userId)
    {
        HttpContext? http = context.GetHttpContext();

        return RealtimeCaller.Member(
            userId,
            NonEmpty(http?.Request.Query[DeviceQuery].FirstOrDefault()),
            RightsOf(user),
            user,
            http?.Request.Headers.AcceptLanguage.ToString(),
            LanguageOf(http),
            CountryOf(http),
            ConnectionBearer.From(http)
        );
    }

    // The same role resolver the web API asks, once per key.
    private HashSet<string> RightsOf(ClaimsPrincipal user) =>
        MediaPermissionCatalog
            .Keys.Where(key => policy.Holds(user, key))
            .ToHashSet(StringComparer.Ordinal);

    private static string? LanguageOf(HttpContext? http) =>
        NonEmpty(http?.Request.Headers.AcceptLanguage.FirstOrDefault()?.Split('_')[0]);

    private static string CountryOf(HttpContext? http) =>
        NonEmpty(http?.Request.Headers[CountryHeader].FirstOrDefault())
        ?? RealtimeCaller.DefaultCountry;

    private static string? NonEmpty(string? value) =>
        string.IsNullOrEmpty(value) switch
        {
            true => null,
            false => value,
        };
}
