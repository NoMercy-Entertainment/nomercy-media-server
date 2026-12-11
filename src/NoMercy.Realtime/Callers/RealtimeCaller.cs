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

    public static RealtimeCaller Member(
        Guid userId,
        string? deviceId,
        bool isOwner,
        bool isModerator = false
    ) =>
        new()
        {
            UserId = userId,
            DeviceId = deviceId,
            IsOwner = isOwner,
            IsModerator = isOwner || isModerator,
        };

    public static RealtimeCaller Guest(string grantId, string partyId) =>
        new() { GrantId = grantId, PartyId = partyId };
}
