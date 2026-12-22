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

namespace NoMercy.Realtime.Resync;

/// <summary>
/// Gives each message of a room the next version of that room and keeps the last ones,
/// so a client that comes back gets what it missed, or "load again" when that is no longer kept.
/// </summary>
public sealed class VersionStore(RealtimeOptions options, TimeProvider time)
{
    private sealed class Room
    {
        public long Last { get; set; }
        public Queue<Envelope> Kept { get; } = new();
    }

    private readonly Dictionary<string, Room> _rooms = [];
    private readonly Lock _lock = new();

    public Envelope Stamp(Envelope envelope)
    {
        lock (_lock)
        {
            if (!_rooms.TryGetValue(envelope.Topic, out Room? room))
                _rooms[envelope.Topic] = room = new()
                {
                    // From the clock: a client that outlives a server restart skips numbers it has passed.
                    Last = time.GetUtcNow().ToUnixTimeMilliseconds(),
                };

            room.Last += 1;
            Envelope stamped = envelope with { Version = room.Last };

            room.Kept.Enqueue(stamped);
            if (room.Kept.Count > options.HistoryPerRoom)
                room.Kept.Dequeue();

            return stamped;
        }
    }

    /// <summary>Drops a room that gets no more messages. A client that comes back to it loads again.</summary>
    public void Forget(string topic)
    {
        lock (_lock)
            _rooms.Remove(topic);
    }

    public RoomResync Since(string topic, long seen)
    {
        lock (_lock)
        {
            long last = _rooms.TryGetValue(topic, out Room? room) switch
            {
                true => room!.Last,
                false => 0,
            };

            // Ahead of the server means the server started again: its versions began anew.
            if (seen > last)
                return new() { Room = topic, Reload = true };

            if (seen == last)
                return new() { Room = topic };

            long oldestKept = room!.Kept.Peek().Version!.Value;

            if (seen + 1 < oldestKept)
                return new() { Room = topic, Reload = true };

            return new()
            {
                Room = topic,
                Envelopes = room.Kept.Where(envelope => envelope.Version > seen).ToList(),
            };
        }
    }
}
