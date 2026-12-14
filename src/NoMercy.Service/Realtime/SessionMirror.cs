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

using NoMercy.Networking.Messaging;
using NoMercy.Realtime;
using NoMercy.Realtime.Rooms;

namespace NoMercy.Service.Realtime;

/// <summary>
/// Sends the user-wide messages of the old music and video hubs a second time, to the user's
/// session room on /realtime, under the same event name. The old send runs first and is not changed.
/// Device and other-connection sends name one old connection, so they pass through only.
/// </summary>
internal sealed class SessionMirror(IClientMessenger old, IRealtimePublisher realtime)
    : MessengerDecorator(old)
{
    private const string MusicHub = "musicHub";
    private const string VideoHub = "videoHub";

    public override async Task SendTo(
        string name,
        string endpoint,
        Guid userId,
        object? data = null
    )
    {
        await Old.SendTo(name, endpoint, userId, data);

        if (SessionRoom(endpoint, userId) is { } room)
            await realtime.ToRoom(room, name, data);
    }

    private static string? SessionRoom(string endpoint, Guid userId) =>
        endpoint switch
        {
            MusicHub => RoomNames.MusicSession(userId.ToString()),
            VideoHub => RoomNames.VideoSession(userId.ToString()),
            _ => null,
        };
}
