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

using NoMercy.Rune.Realtime;

namespace NoMercy.Realtime;

/// <summary>The one way a feature sends: to a room, a user, a device or the whole server. Each message gets its room's next version.</summary>
public interface IRealtimePublisher
{
    Task ToRoom(string room, string @event, object? payload);

    /// <summary>Everyone in the room but one connection (the sender of an echo); answers the envelope it sent, with its version.</summary>
    Task<Envelope> ToRoomExcept(string room, string connectionId, string @event, object? payload);

    Task ToUser(Guid userId, string @event, object? payload);

    Task ToDevice(string deviceId, string @event, object? payload);

    Task ToEveryone(string @event, object? payload);

    /// <summary>One connection only, under the topic it would hear in a room (a guest has no device room).</summary>
    Task ToConnection(string connectionId, string topic, string @event, object? payload);
}
