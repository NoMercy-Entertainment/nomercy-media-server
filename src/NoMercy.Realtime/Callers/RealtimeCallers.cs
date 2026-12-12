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

    public RealtimeCaller? Of(HubCallerContext context)
    {
        ClaimsPrincipal? user = context.User;

        if (user is null)
            return null;

        RealtimeCaller? guest = guests.GuestOf(user);

        if (guest is not null)
            return guest;

        Guid userId = user.UserId();

        if (userId == Guid.Empty || !policy.IsAllowed(user))
            return null;

        return MemberOf(context, user, userId);
    }

    private RealtimeCaller MemberOf(HubCallerContext context, ClaimsPrincipal user, Guid userId)
    {
        string? deviceId = context.GetHttpContext()?.Request.Query[DeviceQuery].FirstOrDefault();

        string? device = string.IsNullOrEmpty(deviceId) switch
        {
            true => null,
            false => deviceId,
        };

        return RealtimeCaller.Member(
            userId,
            device,
            policy.IsOwner(user),
            policy.IsModerator(user),
            user,
            LanguageOf(context)
        );
    }

    private static string? LanguageOf(HubCallerContext context) =>
        context.GetHttpContext()?.Request.Headers.AcceptLanguage.ToString();
}
