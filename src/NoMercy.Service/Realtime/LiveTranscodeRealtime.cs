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
using NoMercy.Realtime;
using NoMercy.Realtime.Rooms;

namespace NoMercy.Service.Realtime;

/// <summary>
/// Sends every live transcode message to the old live transcode hub, then to the session's room on /realtime,
/// under the old event name (the message's type name) and with the old fields. Only the session's owner may join that room.
/// </summary>
internal sealed class LiveTranscodeRealtime(ILiveSessionTransport old, IRealtimePublisher realtime)
    : ILiveSessionTransport
{
    public async Task SendToClientAsync(string sessionId, object message, CancellationToken ct)
    {
        await old.SendToClientAsync(sessionId, message, ct);
        await realtime.ToRoom(RoomNames.Transcode(sessionId), message.GetType().Name, message);
    }
}
