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
    private readonly Lock _lock = new();

    public void Open(HubCallerContext context, RealtimeCaller caller)
    {
        lock (_lock)
            _open[context.ConnectionId] = new(context.ConnectionId, caller, context, []);
    }

    public void Close(string connectionId)
    {
        lock (_lock)
            _open.Remove(connectionId);
    }

    public void Joined(string connectionId, string room)
    {
        lock (_lock)
            if (_open.TryGetValue(connectionId, out Connection? connection))
                connection.Rooms.Add(room);
    }

    public void Left(string connectionId, string room)
    {
        lock (_lock)
            if (_open.TryGetValue(connectionId, out Connection? connection))
                connection.Rooms.Remove(room);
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

            List<Connection> revoked = _open
                .Values.Where(connection => connection.Caller.GrantId == grantId)
                .ToList();
            foreach (Connection connection in revoked)
                _open.Remove(connection.Id);

            return revoked;
        }
    }
}
