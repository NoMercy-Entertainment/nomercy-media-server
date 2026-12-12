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

namespace NoMercy.Realtime.Callers;

/// <summary>
/// Who is on the other end of a connection. A member is an account with server access;
/// a guest holds one temporary party grant and is never a member, so it never reaches library rooms.
/// </summary>
public sealed record RealtimeCaller
{
    public Guid? UserId { get; private init; }
    public string? DeviceId { get; private init; }
    public bool IsOwner { get; private init; }

    /// <summary>May manage the server. The owner always may.</summary>
    public bool IsModerator { get; private init; }
    public string? GrantId { get; private init; }
    public string? PartyId { get; private init; }

    public bool IsGuest => GrantId is not null;

    private static readonly IReadOnlySet<string> NoPermissions = new HashSet<string>();

    /// <summary>The guest permissions the owner consented to. Empty for a member, who needs none, and for a guest by default.</summary>
    public IReadOnlySet<string> Permissions { get; private init; } = NoPermissions;

    /// <summary>The signed-in principal and the Accept-Language the connection opened with, for services that act as the user.</summary>
    public ClaimsPrincipal? User { get; private init; }

    public string? AcceptLanguage { get; private init; }

    public const string DefaultCountry = "US";

    /// <summary>The language code of the Accept-Language the connection opened with; null when it sent none.</summary>
    public string? Language { get; private init; }

    public string Country { get; private init; } = DefaultCountry;

    /// <summary>The token the connection presented, for services that call another service as the user.</summary>
    public string? Bearer { get; private init; }

    public static RealtimeCaller Member(
        Guid userId,
        string? deviceId,
        bool isOwner,
        bool isModerator = false,
        ClaimsPrincipal? user = null,
        string? acceptLanguage = null,
        string? language = null,
        string country = DefaultCountry,
        string? bearer = null
    ) =>
        new()
        {
            UserId = userId,
            DeviceId = deviceId,
            IsOwner = isOwner,
            IsModerator = isOwner || isModerator,
            User = user,
            AcceptLanguage = acceptLanguage,
            Language = language,
            Country = country,
            Bearer = bearer,
        };

    public static RealtimeCaller Guest(
        string grantId,
        string partyId,
        IReadOnlySet<string>? permissions = null
    ) =>
        new()
        {
            GrantId = grantId,
            PartyId = partyId,
            Permissions = permissions ?? NoPermissions,
        };
}
