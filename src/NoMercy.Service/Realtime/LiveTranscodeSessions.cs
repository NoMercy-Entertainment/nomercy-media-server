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

using NoMercy.Encoder.LiveTranscode;
using NoMercy.Realtime.Rooms;

namespace NoMercy.Service.Realtime;

internal sealed class LiveTranscodeSessions(ISessionManager sessions) : ITranscodeSessions
{
    public string? OwnerOf(string sessionId) => sessions.GetOwnerUserId(sessionId);
}

/// <summary>A viewer in a transcode room counts as subscribed, as it does on the old live transcode hub.</summary>
internal sealed class LiveTranscodePresence(ILiveSessionPresenceTracker tracker) : IRoomPresence
{
    public string Kind => RoomNames.TranscodeKind;

    public void Joined(string connectionId, string room) =>
        tracker.OnSubscribed(connectionId, RoomNames.IdOf(room));

    public void Left(string connectionId, string room) =>
        tracker.OnUnsubscribed(connectionId, RoomNames.IdOf(room));

    public void Closed(string connectionId) => tracker.OnConnectionClosed(connectionId);
}
