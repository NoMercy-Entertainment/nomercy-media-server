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

public interface ITranscodeSessions
{
    /// <summary>The user id that owns the live transcode session, or nothing when the session does not exist.</summary>
    string? OwnerOf(string sessionId);
}

internal sealed class NoTranscodeSessions : ITranscodeSessions
{
    public string? OwnerOf(string sessionId) => null;
}

/// <summary>A live transcode room is open to the one user who owns the session.</summary>
public sealed class TranscodeRoomAccess(ITranscodeSessions sessions) : IRoomAccess
{
    public string Kind => RoomNames.TranscodeKind;

    public bool CanJoin(RealtimeCaller caller, string id) =>
        caller is { IsGuest: false, UserId: { } userId }
        && string.Equals(sessions.OwnerOf(id), userId.ToString(), StringComparison.OrdinalIgnoreCase);
}
