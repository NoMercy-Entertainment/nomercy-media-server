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

using NoMercy.Realtime.Callers;

namespace NoMercy.Realtime.Rooms;

/// <summary>
/// The playback rooms of a user (the user id) and of a watch party (the party id). A member joins their own;
/// a guest joins only the room of the party their grant names.
/// </summary>
public sealed class SessionRoomAccess(string kind) : IRoomAccess
{
    public string Kind => kind;

    public bool CanJoin(RealtimeCaller caller, string id) =>
        caller switch
        {
            { IsGuest: true } => caller.PartyId == id,
            { UserId: { } userId } => userId.ToString() == id,
            _ => false,
        };
}
