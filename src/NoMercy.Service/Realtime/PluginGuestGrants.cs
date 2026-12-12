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
using NoMercy.Authorization;
using NoMercy.PluginSdk.Abstractions;
using NoMercy.PluginSdk.Capabilities;
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Guests;

namespace NoMercy.Service.Realtime;

/// <summary>Asks only plugins holding a consented guest grant who a signed-in account is; the guest gets exactly those permissions.</summary>
internal sealed class PluginGuestGrants(
    IPluginManager plugins,
    IPluginGrantStore grants,
    ILogger<PluginGuestGrants> logger
) : IGuestGrants
{
    public RealtimeCaller? GuestOf(ClaimsPrincipal user)
    {
        Guid subject = user.UserId();

        if (subject == Guid.Empty)
            return null;

        foreach (IGuestResolver resolver in plugins.GetPluginsOfType<IGuestResolver>())
        {
            IReadOnlySet<string> held = PermissionsHeldBy(resolver);

            if (held.Count == 0)
                continue;

            if (TicketOf(resolver, subject) is { } ticket)
                return RealtimeCaller.Guest(
                    PluginGuestGrantId.Of(resolver.Id, ticket.GrantId),
                    ticket.PartyId,
                    held
                );
        }

        return null;
    }

    private IReadOnlySet<string> PermissionsHeldBy(IGuestResolver resolver) =>
        grants
            .Granted(resolver.Id, PluginGrantKind.GuestAccess)
            .Where(GuestPermission.IsGrantable)
            .ToHashSet(StringComparer.Ordinal);

    private GuestTicket? TicketOf(IGuestResolver resolver, Guid subject)
    {
        try
        {
            return resolver.Resolve(subject) switch
            {
                { GrantId: not (null or ""), PartyId: not (null or "") } ticket => ticket,
                _ => null,
            };
        }
        catch (Exception exception)
        {
            logger.LogWarning(
                exception,
                "Guest resolver {Plugin} failed; it names no guest",
                resolver.Id
            );
            return null;
        }
    }
}
