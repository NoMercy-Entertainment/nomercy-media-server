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

using Microsoft.AspNetCore.SignalR;
using NoMercy.Realtime.Callers;
using NoMercy.Realtime.Rooms;

namespace NoMercy.Realtime;

/// <summary>The open connections: who they are and which rooms they are in, so a revoked grant can be closed at once.</summary>
public sealed class RealtimeConnections
{
    public sealed record Connection(
        string Id,
        RealtimeCaller Caller,
        HubCallerContext Context,
        HashSet<string> Rooms
    );

    private readonly Dictionary<string, Connection> _open = [];
    private readonly HashSet<string> _revokedGrants = [];
    private readonly Dictionary<string, IRoomWatcher> _watchers;
    private readonly Dictionary<string, IRoomPresence> _presences;
    private readonly Lock _lock = new();

    public RealtimeConnections()
        : this([]) { }

    public RealtimeConnections(IEnumerable<IRoomWatcher> watchers)
        : this(watchers, []) { }

    public RealtimeConnections(
        IEnumerable<IRoomWatcher> watchers,
        IEnumerable<IRoomPresence> presences
    )
    {
        _watchers = watchers.ToDictionary(watcher => watcher.Room);
        _presences = presences.ToDictionary(presence => presence.Kind);
    }

    public void Open(HubCallerContext context, RealtimeCaller caller)
    {
        lock (_lock)
            _open[context.ConnectionId] = new(context.ConnectionId, caller, context, []);
    }

    public void Close(string connectionId)
    {
        lock (_lock)
            if (_open.Remove(connectionId, out Connection? connection))
            {
                foreach (IRoomPresence presence in PresencesOf(connection.Rooms))
                    presence.Closed(connectionId);
                Emptied(connection.Rooms);
            }
    }

    public void Joined(string connectionId, string room)
    {
        lock (_lock)
        {
            if (!_open.TryGetValue(connectionId, out Connection? connection))
                return;

            // The watcher is told under the lock, so a join and a leave reach it in their order.
            if (!connection.Rooms.Add(room))
                return;

            Presence(room)?.Joined(connectionId, room);
            if (InRoom(room) == 1)
                Watcher(room)?.Watched();
        }
    }

    public void Left(string connectionId, string room)
    {
        lock (_lock)
            if (
                _open.TryGetValue(connectionId, out Connection? connection)
                && connection.Rooms.Remove(room)
            )
            {
                Presence(room)?.Left(connectionId, room);
                Emptied([room]);
            }
    }

    private IRoomWatcher? Watcher(string room) => _watchers.GetValueOrDefault(room);

    private IRoomPresence? Presence(string room) =>
        _presences.GetValueOrDefault(RoomNames.KindOf(room));

    private IEnumerable<IRoomPresence> PresencesOf(IEnumerable<string> rooms) =>
        rooms.Select(Presence).OfType<IRoomPresence>().Distinct();

    private int InRoom(string room) =>
        _open.Values.Count(connection => connection.Rooms.Contains(room));

    private void Emptied(IEnumerable<string> rooms)
    {
        foreach (string room in rooms)
            if (Watcher(room) is { } watcher && InRoom(room) == 0)
                watcher.Unwatched();
    }

    public bool IsRevoked(RealtimeCaller caller)
    {
        lock (_lock)
            return caller.GrantId is not null && _revokedGrants.Contains(caller.GrantId);
    }

    /// <summary>Marks the grant revoked and hands back its open connections, taken off the list.</summary>
    public IReadOnlyList<Connection> Revoke(string grantId)
    {
        lock (_lock)
        {
            _revokedGrants.Add(grantId);

            return TakeOff(connection => connection.Caller.GrantId == grantId);
        }
    }

    /// <summary>Hands back the open guest connections whose grant matches, taken off the list. Their grants are not marked revoked.</summary>
    public IReadOnlyList<Connection> TakeOffGuests(Func<string, bool> grantMatches)
    {
        lock (_lock)
            return TakeOff(connection =>
                connection.Caller.GrantId is { } grantId && grantMatches(grantId)
            );
    }

    private List<Connection> TakeOff(Func<Connection, bool> matches)
    {
        List<Connection> taken = _open.Values.Where(matches).ToList();
        foreach (Connection connection in taken)
            _open.Remove(connection.Id);
        Emptied(taken.SelectMany(connection => connection.Rooms));

        return taken;
    }
}
